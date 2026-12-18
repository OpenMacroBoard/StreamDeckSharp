using OpenMacroBoard.SDK;
using SkiaSharp;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// What the tasks use to talk to the user and to the log: instructions on the console,
/// answers from the device or the PC keyboard, and the events of the board.
/// </summary>
internal sealed class Guide
{
    private const string SkipOrRetry = "S skips, R starts this task again";

    private static readonly TimeSpan PauseTime = TimeSpan.FromMilliseconds(1200);

    private readonly BlockingCollection<string> events = [];
    private readonly Lock screenLock = new();
    private readonly List<(string Text, bool IsNotice)> notes = [];
    private string heading = string.Empty;

    public Guide(RunLog log, IMacroBoard board, int seed)
    {
        Log = log;
        Board = board;
        Random = new Random(seed);

        if (board is null)
        {
            return;
        }

        board.KeyStateChanged += (_, e) => Add($"key {e.Key} {(e.IsDown ? "down" : "up")}");
        board.ButtonStateChanged += (_, e) => Add($"button {e.Button} {(e.IsDown ? "down" : "up")}");
        board.DialRotated += (_, e) => Add($"dial {e.Dial} steps {e.Steps}");
        board.ConnectionStateChanged += (_, e) => Add($"connected {e.NewConnectionState}");

        board.Touched += (_, e) => Add(
            $"touch {e.TouchSurface} {e.Gesture} {e.Position.X},{e.Position.Y} -> {e.EndPosition.X},{e.EndPosition.Y}"
        );
    }

    public RunLog Log { get; }

    /// <summary>
    /// The board, or null when another program (the Elgato software) drives the device.
    /// </summary>
    public IMacroBoard Board { get; }

    public Random Random { get; }

    /// <summary>
    /// Whether answers can be given by pressing keys of the device.
    /// </summary>
    public bool AnswerOnDevice { get; private set; }

    /// <summary>
    /// Starts the screen of a task: everything before it is removed.
    /// </summary>
    public void StartTask(int number, string title)
    {
        lock (screenLock)
        {
            heading = $"[{number}] {title}";
            notes.RemoveAll(note => !note.IsNotice);
            Redraw();
        }
    }

    /// <summary>
    /// Tells the user something about the current task. It stays on the screen until the
    /// next question was shown with it.
    /// </summary>
    public void Say(string text)
    {
        Log.Write("said", ("text", text));
        Show(text, false);
    }

    /// <summary>
    /// Tells the user something that must not get lost when the next task clears the screen
    /// (a task failed, for example). It is shown until a question was shown with it.
    /// </summary>
    public void Notice(string text)
    {
        Show(text, true);
    }

    /// <summary>
    /// Notes in the log what was just sent to the device.
    /// </summary>
    public void Sent(string what, params (string Name, object Value)[] data)
    {
        Log.Write("sent", [("what", what), .. data]);
    }

    /// <summary>
    /// Waits a moment, so things that follow each other can be told apart in the capture
    /// and the user can look at the device.
    /// </summary>
    public void Pause()
    {
        Thread.Sleep(PauseTime);
        Drain();
    }

    /// <summary>
    /// Forgets the events that happened so far.
    /// </summary>
    public void Drain()
    {
        while (events.TryTake(out _))
        {
            // Nothing to do with them, they are in the log.
        }
    }

    /// <summary>
    /// Shows an instruction and waits for Enter.
    /// </summary>
    /// <returns>False if the user skipped with S.</returns>
    /// <exception cref="RetryTaskException">The user asked to start the task again.</exception>
    public bool Do(string instruction)
    {
        Prompt('>', instruction);
        Console.Write($"    Enter when done, {SkipOrRetry}: ");
        Log.Write("instruction", ("text", instruction));

        while (true)
        {
            var key = Console.ReadKey(true).Key;

            if (key == ConsoleKey.Enter)
            {
                Console.WriteLine("done");
                Log.Write("instruction-done");
                return true;
            }

            if (key == ConsoleKey.S)
            {
                Console.WriteLine("skipped");
                Log.Write("instruction-skipped");
                return false;
            }

            if (key == ConsoleKey.R)
            {
                throw Retry();
            }
        }
    }

    /// <summary>
    /// Shows an instruction and waits until the board reported the events in this order.
    /// An entry that ends with a star only has to start like that. S skips.
    /// </summary>
    /// <exception cref="RetryTaskException">The user asked to start the task again.</exception>
    public bool Expect(string instruction, params string[] expected)
    {
        Drain();
        Prompt('>', instruction);
        Console.WriteLine($"    ({SkipOrRetry})");
        Log.Write("instruction", ("text", instruction), ("expected", expected));

        var next = 0;

        while (next < expected.Length)
        {
            var key = Console.KeyAvailable ? Console.ReadKey(true).Key : ConsoleKey.None;

            if (key == ConsoleKey.S)
            {
                Log.Write("result", ("outcome", "skipped"), ("missing", expected.Skip(next).ToArray()));
                Tell("skipped");
                return false;
            }

            if (key == ConsoleKey.R)
            {
                throw Retry();
            }

            if (!events.TryTake(out var seen, 50))
            {
                continue;
            }

            var wanted = expected[next];
            var matches = wanted.EndsWith('*') ? seen.StartsWith(wanted[..^1], StringComparison.Ordinal) : seen == wanted;

            if (matches)
            {
                next++;
            }
            else if (!seen.StartsWith("button ", StringComparison.Ordinal) || wanted.StartsWith("button ", StringComparison.Ordinal))
            {
                // Keys are also reported as buttons; that is no surprise.
                Log.Write("result", ("outcome", "unexpected"), ("seen", seen), ("waitingFor", wanted));
                Tell($"got \"{seen}\", waiting for \"{wanted}\"");
            }
        }

        Log.Write("result", ("outcome", "ok"));
        Tell("ok");
        return true;
    }

    /// <summary>
    /// Finds out whether the user can answer on the device: draws YES and NO and asks for YES.
    /// </summary>
    public void CheckAnswersOnDevice()
    {
        Log.Write("answer-check");

        if (Board is null || Board.Keys.Count < 2)
        {
            return;
        }

        var keys = AnswerKeys(2);
        ShowAnswerKeys(keys, ["YES", "NO"]);

        lock (screenLock)
        {
            heading = "Before the tasks: can you answer on the device?";
        }

        Prompt('>', "Two keys should show YES and NO. Press the key that shows YES.");
        Console.WriteLine("    (If the keys show nothing like that, press N on the PC keyboard.)");
        Drain();

        while (true)
        {
            if (Console.KeyAvailable && Console.ReadKey(true).Key is ConsoleKey.N or ConsoleKey.S)
            {
                Log.Write("answer-check-result", ("onDevice", false), ("reason", "user saw no YES key"));
                break;
            }

            if (events.TryTake(out var seen, 50) && TryReadKeyDown(seen, out var keyId))
            {
                AnswerOnDevice = keyId == keys[0];
                Log.Write("answer-check-result", ("onDevice", AnswerOnDevice), ("yesDrawnOnKey", keys[0]), ("pressedKey", keyId));
                break;
            }
        }

        ClearAnswerKeys(keys);

        var conclusion = AnswerOnDevice
            ? "Good: answer questions by pressing the key with your answer. The PC keyboard works too."
            : "Answers on the device do not work reliably, so answer on the PC keyboard.";

        // A notice, so it is still there when the first task clears the screen.
        Log.Write("said", ("text", conclusion));
        Notice(conclusion);
    }

    public bool AskYesNo(string name, string question)
    {
        return Ask(name, question, "yes", "no") == "yes";
    }

    /// <summary>
    /// Asks a question with a few possible answers. They are drawn on keys of the device
    /// (if that works) and numbered on the console.
    /// </summary>
    /// <returns>The chosen answer, or "skipped".</returns>
    /// <exception cref="RetryTaskException">The user asked to start the task again.</exception>
    public string Ask(string name, string question, params string[] options)
    {
        // Time to look at the device before answers cover some keys.
        Pause();

        var onDevice = AnswerOnDevice && Board.Keys.Count >= options.Length;
        var keys = onDevice ? AnswerKeys(options.Length) : [];

        if (onDevice)
        {
            ShowAnswerKeys(keys, [.. options.Select(o => o.ToUpperInvariant())]);
        }

        var numbered = string.Join("  ", options.Select((o, i) => $"{i + 1}={o}"));
        Prompt('?', question);
        Console.Write($"    {(onDevice ? "Press the answer on the device, or type " : "Type ")}{numbered}  ({SkipOrRetry}): ");
        Drain();

        string answer = null;
        var via = "console";
        var pressedKey = -1;
        var wantsRetry = false;

        while (answer is null && !wantsRetry)
        {
            if (Console.KeyAvailable)
            {
                var key = Console.ReadKey(true);
                var number = key.KeyChar - '1';

                if (key.Key == ConsoleKey.S)
                {
                    answer = "skipped";
                }
                else if (key.Key == ConsoleKey.R)
                {
                    wantsRetry = true;
                }
                else if (number >= 0 && number < options.Length)
                {
                    answer = options[number];
                }
            }
            else if (events.TryTake(out var seen, 50) && onDevice && TryReadKeyDown(seen, out pressedKey))
            {
                var index = Array.IndexOf(keys, pressedKey);

                if (index >= 0)
                {
                    answer = options[index];
                    via = "device";
                }
            }
        }

        if (!wantsRetry)
        {
            Console.WriteLine(answer);
            Log.Write("answer", ("name", name), ("question", question), ("options", options), ("answer", answer), ("via", via), ("pressedKey", pressedKey));
        }

        if (onDevice)
        {
            // Let the key come up again, then remove the answers.
            Thread.Sleep(400);
            ClearAnswerKeys(keys);
        }

        if (wantsRetry)
        {
            throw Retry();
        }

        return answer;
    }

    /// <summary>
    /// Asks the user to press one key of the device that the task described ("the red key").
    /// The PC keyboard can be used instead: T, then row and column.
    /// </summary>
    /// <returns>The pressed key, or -1 if the user skipped.</returns>
    /// <exception cref="RetryTaskException">The user asked to start the task again.</exception>
    public int PickKey(string name, string question)
    {
        Prompt('?', question);
        Console.WriteLine($"    Press that key on the device.  (T to type its row and column instead, {SkipOrRetry})");
        Drain();

        var keyId = -1;
        var via = "device";

        while (true)
        {
            if (Console.KeyAvailable)
            {
                var key = Console.ReadKey(true).Key;

                if (key == ConsoleKey.S)
                {
                    via = "skipped";
                    break;
                }

                if (key == ConsoleKey.R)
                {
                    throw Retry();
                }

                if (key == ConsoleKey.T && TryReadRowAndColumn(out keyId))
                {
                    via = "console";
                    break;
                }
            }
            else if (events.TryTake(out var seen, 50) && TryReadKeyDown(seen, out keyId))
            {
                break;
            }
        }

        Log.Write("picked-key", ("name", name), ("question", question), ("key", keyId), ("via", via));
        Tell(keyId < 0 ? "skipped" : $"key {keyId}");

        // Let the key come up again.
        Thread.Sleep(400);
        return keyId;
    }

    public string AskText(string name, string question)
    {
        Prompt('?', question);
        Console.Write("    Type it, then Enter (empty to skip): ");
        var answer = Console.ReadLine() ?? string.Empty;
        Log.Write("answer", ("name", name), ("question", question), ("answer", answer.Trim()), ("via", "console"));
        return answer.Trim();
    }

    /// <summary>
    /// Shows an instruction, waits for Enter and returns how far the dial was turned meanwhile.
    /// </summary>
    public int? CountDialSteps(string instruction, int dialId)
    {
        Drain();

        if (!Do(instruction))
        {
            return null;
        }

        var sum = 0;

        while (events.TryTake(out var seen))
        {
            if (seen.Split(' ') is ["dial", var dial, "steps", var steps] && dial == dialId.ToString(CultureInfo.InvariantCulture))
            {
                sum += int.Parse(steps, CultureInfo.InvariantCulture);
            }
        }

        Tell($"{sum} steps");
        return sum;
    }

    private static bool TryReadKeyDown(string seen, out int keyId)
    {
        keyId = -1;

        return seen.Split(' ') is ["key", var id, "down"]
            && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out keyId);
    }

    private static SKColor ColorOf(string option)
    {
        return option.ToUpperInvariant() switch
        {
            "YES" or "CORRECT" => new SKColor(0x00, 0x96, 0x30),
            "NO" => new SKColor(0xB0, 0x10, 0x10),
            "RED" => SKColors.Red,
            "GREEN" => SKColors.Lime,
            "BLUE" => SKColors.Blue,
            _ => new SKColor(0x3A, 0x45, 0x5C),
        };
    }

    /// <summary>
    /// The user wants the task again. The caller throws what this returns, and whoever runs
    /// the tasks notes it in the log.
    /// </summary>
    private static RetryTaskException Retry()
    {
        Console.WriteLine("again");
        return new RetryTaskException();
    }

    private void Add(string text)
    {
        Log.Write("event", ("text", text));
        events.Add(text);

        if (text == "connected False")
        {
            lock (screenLock)
            {
                Console.WriteLine("    ! The device was disconnected (noted in the log).");
            }
        }
    }

    /// <summary>
    /// Says how a question or an instruction ended. Unlike <see cref="Say"/> this is gone
    /// with the next question.
    /// </summary>
    private void Tell(string text)
    {
        Log.Write("said", ("text", text));

        lock (screenLock)
        {
            Console.WriteLine("    " + text);
        }
    }

    private void Show(string text, bool isNotice)
    {
        lock (screenLock)
        {
            notes.Add((text, isNotice));
            Console.WriteLine("    " + text);
        }
    }

    /// <summary>
    /// Shows a question or an instruction alone on the screen, below the task and what was
    /// said since the last one.
    /// </summary>
    private void Prompt(char mark, string text)
    {
        lock (screenLock)
        {
            Redraw();
            notes.Clear();
            Screen.WriteLineBright($"  {mark} {text}");
        }
    }

    private void Redraw()
    {
        Screen.Clear();
        Console.WriteLine(heading);

        foreach (var (text, _) in notes)
        {
            Console.WriteLine("    " + text);
        }
    }

    /// <summary>
    /// The keys for answers: in the last row and as far apart as possible, so a slip of the
    /// finger does not hit another answer.
    /// </summary>
    private int[] AnswerKeys(int count)
    {
        var keys = Board.Keys;
        var firstOfLastRow = keys.Count - keys.CountX;

        if (keys.CountX < count)
        {
            return [.. Enumerable.Range(keys.Count - count, count)];
        }

        return [.. Enumerable.Range(0, count).Select(i => firstOfLastRow + (count == 1 ? 0 : i * (keys.CountX - 1) / (count - 1)))];
    }

    private void ShowAnswerKeys(int[] keys, string[] labels)
    {
        for (var i = 0; i < keys.Length; i++)
        {
            Board.SetKeyBitmap(keys[i], TestImages.Label(Board.Displays[keys[i]].Size, labels[i], ColorOf(labels[i])));
        }

        Log.Write("answer-keys-shown", ("keys", keys), ("labels", labels));
    }

    private void ClearAnswerKeys(int[] keys)
    {
        foreach (var key in keys)
        {
            Board.SetKeyBitmap(key, KeyBitmap.Black);
        }

        Log.Write("answer-keys-cleared", ("keys", keys));
    }

    private bool TryReadRowAndColumn(out int keyId)
    {
        keyId = -1;
        Console.Write("    Row and column, counted from 1 at the top left (for example \"2 3\"): ");

        var parts = (Console.ReadLine() ?? string.Empty).Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != 2
            || !int.TryParse(parts[0], out var row)
            || !int.TryParse(parts[1], out var column)
            || row < 1 || column < 1 || column > Board.Keys.CountX || row > Board.Keys.CountY)
        {
            Tell("That is no key of this device. Press the key, or T to try again.");
            return false;
        }

        keyId = ((row - 1) * Board.Keys.CountX) + column - 1;
        return true;
    }
}
