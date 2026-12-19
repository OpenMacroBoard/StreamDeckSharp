using StreamDeckSharp.Internals.HidComDriver;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// Finds out how a device works, one step after the other, and each step only uses what the
/// steps before it found out: first what the device says about itself, then its keys, then
/// whether it shows images at all, then how they have to be turned. From there on the questions
/// and the answers are on the keys of the device.
/// </summary>
internal sealed class Probe
{
    /// <summary>
    /// The name of the key for "none of them" and "can't tell" in <see cref="PageShown"/>.
    /// </summary>
    public const string NoneKey = "NONE";

    /// <summary>
    /// The name of the key that shows more keys to choose from in <see cref="PageShown"/>.
    /// </summary>
    public const string MoreKey = "MORE";

    /// <summary>
    /// The name of the key that shows something again in <see cref="PageShown"/>.
    /// </summary>
    public const string AgainKey = "AGAIN";

    /// <summary>
    /// The name of the key that starts something, or ends looking at it, in <see cref="PageShown"/>.
    /// </summary>
    public const string StartKey = "START";

    private const int None = -1;
    private const int More = -2;
    private const int Again = -3;

    private static readonly int[] KeySizes = [64, 72, 80, 96, 112, 120, 144];
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private readonly IProbeTarget target;
    private readonly IProbeConsole console;
    private readonly InputReader reader;
    private readonly ProbeReport report = new();

    /// <summary>
    /// The numbers of the buttons that are no keys, as they are in the key reports, in the order a person used them.
    /// </summary>
    private readonly List<int> otherButtons = [];

    private ProbeScreen? screen;
    private string about = string.Empty;
    private bool textWorks;
    private bool imagesWork;
    private bool includeSerialNumber;
    private int keysSeen;
    private int lastPressed = -1;
    private (int Width, int Height, Orientation Orientation)? panel;
    private Window? window;

    public Probe(IProbeTarget target, IProbeConsole console)
    {
        this.target = target;
        this.console = console;
        reader = new InputReader(target);
    }

    /// <summary>
    /// Gets or sets what is called when the keys of the device wait for a press: with the
    /// names of the keys that can be pressed and their positions. Tests answer with it.
    /// </summary>
    public Action<IReadOnlyDictionary<string, int>>? PageShown { get; set; }

    /// <summary>
    /// Gets or sets where the variation of the questions comes from. Tests set one that always gives the same.
    /// </summary>
    public Random Random { get; set; } = new();

    private DeviceFacts Facts => report.Facts;

    private ProbeScreen Screen => screen ?? throw new InvalidOperationException("The keys are not known yet.");

    public ProbeReport Run(bool includeSerialNumber)
    {
        report.Tool = "StreamDeckSharp.DeviceProbe";
        report.StartedUtc = DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture);
        report.OperatingSystem = System.Runtime.InteropServices.RuntimeInformation.OSDescription;
        report.Facts = target.ReadFacts(includeSerialNumber);
        this.includeSerialNumber = includeSerialNumber;

        try
        {
            if (FindKeys() && ReadUnitInformation() && FindImages())
            {
                FindImageSize();
                CheckKeyNumbers();
                CheckColors();
                CheckBrightness();
                CheckLogo();
                CheckOtherButtons();
                CheckButtonLights();
                CollectOtherInput();
                FindOtherScreens();
                FindPanel();
                MeasurePositions();
                MeasureWindow();
                MeasureGaps();
                CheckLibrary();
            }
        }
        catch (OperationCanceledException)
        {
            Add("Run", "stopped with ESC before the end");
        }

        if (screen is not null && imagesWork)
        {
            screen.SetBrightness(100);
            screen.ShowLogo();
        }

        // Last, because nobody knows what reading a report that is not documented does to a device.
        target.ReadFeatureReports(Facts, includeSerialNumber, onlyUnitInformation: false);

        report.OtherInputReports.AddRange(Summarize(reader.OtherReports));

        return report;
    }

    /// <summary>
    /// Makes a long list of reports short: for each kind how often it came, and some examples.
    /// </summary>
    private static IEnumerable<string> Summarize(List<string> reports)
    {
        // The first two bytes say what a report is in every protocol that is known.
        foreach (var kind in reports.GroupBy(r => r[..Math.Min(4, r.Length)]))
        {
            yield return $"{kind.Count()} reports that begin with {kind.Key}, for example:";

            foreach (var example in kind.Distinct().Take(12))
            {
                yield return "  " + example;
            }
        }
    }

    /// <summary>
    /// Says whether a report looks like a pressed key, in every format that is known: a byte
    /// after the report ID that is 1.
    /// </summary>
    private static bool HasPressedKey(byte[] report)
    {
        return report.AsSpan(Math.Min(1, report.Length)).Contains((byte)1);
    }

    /// <summary>
    /// Says what is in a report without its many zeros: its length, its first four bytes, and
    /// every later byte that is not zero with its position.
    /// </summary>
    private static string Describe(byte[] report)
    {
        var start = Convert.ToHexString(report.AsSpan(0, Math.Min(4, report.Length)));
        var later = Enumerable.Range(4, Math.Max(0, report.Length - 4)).Where(i => report[i] != 0).Select(i => $"[{i}]={report[i]:X2}").ToList();

        return $"{report.Length} bytes, {start}, " + (later.Count == 0 ? "then only zeros" : string.Join(" ", later.Take(24)));
    }

    private static Canvas Label(int size, string text, Rgb background)
    {
        return Canvas.Label(size, text, background);
    }

    /// <summary>
    /// Writes down why the run can not go on.
    /// </summary>
    private void Stop(string step, string result, string note = "")
    {
        Add(step, result, note);
        report.Problem = $"{step}: {result}";
    }

    private void Add(string step, string result, string note = "")
    {
        report.Findings.Add(new Finding(step, result, note));
    }

    /// <summary>
    /// Begins a test: from now on the computer shows its name and why it is done above every instruction.
    /// </summary>
    /// <param name="title">The name of the test.</param>
    /// <param name="why">What the test is for, in one or two sentences.</param>
    private void Begin(string title, string why)
    {
        about = $"{title.ToUpperInvariant()}\nWhy this test: {why}\n{new string('-', 60)}";
    }

    private void Say(string text)
    {
        console.Say(about.Length == 0 ? text : $"{about}\n\n{text}");
    }

    // ---------------------------------------------------------------------------------------
    // Step 1: the keys. Nothing is known yet, so the instructions are on the computer.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// The simplest thing first: every key is pressed once, and the computer counts the
    /// different keys it saw. That shows the person and the probe that the device is heard,
    /// and which keys are not.
    /// </summary>
    /// <param name="reports">Gets every report that came.</param>
    /// <returns>False if the person says that keys are missing.</returns>
    /// <exception cref="OperationCanceledException">ESC was pressed.</exception>
    private bool TryCountKeys(List<byte[]> reports)
    {
        var seen = new HashSet<int>();

        while (true)
        {
            var last = reports.Count > 0 ? $"\n(Reports from the device: {reports.Count}. The last one: {Describe(reports[^1])})" : string.Empty;

            Say(
                "Press every key of the device once, in any order.\n\n" +
                $"Different keys seen: {seen.Count}\n" +
                last + "\n\n" +
                "ENTER: every key was pressed."
            );

            var shown = reports.Count;

            while (shown == reports.Count)
            {
                if (reader.TryReadRaw(Poll, out var input))
                {
                    reports.Add(input);

                    // In every format that is known, a pressed key is a byte that is 1.
                    seen.UnionWith(Enumerable.Range(1, Math.Max(0, input.Length - 1)).Where(i => input[i] == 1));
                }

                if (!console.TryReadKey(out var key))
                {
                    continue;
                }

                if (key == ConsoleKey.Escape)
                {
                    throw new OperationCanceledException();
                }

                if (key == ConsoleKey.Enter)
                {
                    return AskKeyCount(seen.Count);
                }
            }
        }
    }

    private bool AskKeyCount(int count)
    {
        keysSeen = count;
        return AskYesNo(
            $"The computer saw {count} different keys.\n\n" +
            "Is that the number of keys the device has?\n\n" +
            "Y: yes.    N: no, it has more or fewer."
        );
    }

    private bool AskYesNo(string text)
    {
        Say(text);

        while (true)
        {
            if (!console.TryReadKey(out var key))
            {
                console.Wait(Poll);
                continue;
            }

            switch (key)
            {
                case ConsoleKey.Y: return true;
                case ConsoleKey.N: return false;
                case ConsoleKey.Escape: throw new OperationCanceledException();
            }
        }
    }

    private bool ReadUnitInformation()
    {
        // The one report that says how large the images are. It is documented, and the keys
        // are known by now, so it can not be the reason if they are not seen.
        target.ReadFeatureReports(Facts, includeSerialNumber, onlyUnitInformation: true);
        return true;
    }

    private bool FindKeys()
    {
        var corners = new[] { "TOP LEFT", "TOP RIGHT", "BOTTOM LEFT", "BOTTOM RIGHT" };
        var all = new List<byte[]>();
        var presses = new List<byte[]>();

        Begin("Every key", "Before anything is sent to the device, this shows that the computer hears it, and whether it hears all of its keys.");

        if (!TryCountKeys(all))
        {
            Stop("Keys", "not every key was seen when it was pressed", string.Join(" | ", all.Take(60).Select(Describe)));
            return false;
        }

        Begin("Corners", "The keys in the four corners say how many columns and rows the device has, where the keys are in a report, and how the device numbers them.");

        for (var index = 0; index < corners.Length; index++)
        {
            // What the device sent before the question is no answer to it.
            while (reader.TryReadRaw(TimeSpan.FromMilliseconds(20), out var old))
            {
                all.Add(old);
            }

            Say(
                $"Good. Now press the key in the {corners[index]} corner of the device. ({index + 1} of 4)\n\n" +
                "(Only one row of keys? Then top and bottom are the same key.)\n" +
                "(Nothing happens? ESC ends the test and writes down what is known.)"
            );

            // A device also sends reports in which nothing is pressed. Only a report with a
            // pressed key is the answer.
            byte[] press;

            do
            {
                TryWaitForReport(null, out press);
                all.Add(press);
            }
            while (!HasPressedKey(press));

            presses.Add(press);

            // The report of the release shows which bytes stay the same.
            while (TryWaitForReport(TimeSpan.FromSeconds(5), out var release))
            {
                all.Add(release);

                if (!HasPressedKey(release))
                {
                    break;
                }
            }
        }

        var format = InputReader.FindFormat(all);
        var indexes = format is null ? [] : presses.ConvertAll(p => InputReader.FirstPressed(format, p));

        if (format is null || indexes.Contains(null))
        {
            Stop("Keys", "the reports of the four corner keys were not understood", string.Join(" | ", all.Select(r => Convert.ToHexString(r.AsSpan(0, Math.Min(40, r.Length))))));
            return false;
        }

        var grid = KeyGrid.FromCorners(indexes[0]!.Value, indexes[1]!.Value, indexes[2]!.Value, indexes[3]!.Value);

        if (grid is null)
        {
            Stop("Keys", $"the corner keys have the numbers {string.Join(", ", indexes)} (top left, top right, bottom left, bottom right), which is no grid the probe knows");
            return false;
        }

        reader.Format = format;
        screen = new ProbeScreen(target, grid);

        var isAsKnown = Facts.KnownToLibraryAs.Length == 0 || (Facts.KnownCountX == grid.CountX && Facts.KnownCountY == grid.CountY);
        Add("Keys", $"{grid.CountX} columns, {grid.CountY} rows", isAsKnown ? string.Empty : $"DIFFERENT: the library has {Facts.KnownCountX} x {Facts.KnownCountY}");

        var reports = format.HasCommandByte
            ? $"main protocol: 01 00, the count ({format.Count}) as two bytes, then one byte for each button"
            : $"one byte for each key, the first at offset {format.Offset}";

        Add("Key reports", reports, format.Count > grid.Count ? $"{format.Count - grid.Count} more buttons than keys" : string.Empty);

        if (keysSeen != grid.Count)
        {
            Add("Keys", $"{keysSeen} different keys were seen when every key was pressed", $"DIFFERENT: the corners say {grid.Count}");
        }

        var numbers = grid.IsRowByRowFromTopLeft
            ? "row by row from the top left, beginning with 0"
            : $"top left is {grid.First}, next column {grid.StepX:+0;-0}, next row {grid.StepY:+0;-0}";

        Add("Key numbers in reports", numbers);

        if (grid.Count < 3)
        {
            Stop("Images", "not tried: the questions need at least three keys");
            return false;
        }

        return true;
    }

    private bool TryWaitForReport(TimeSpan? timeout, out byte[] input)
    {
        var end = timeout is null ? DateTime.MaxValue : DateTime.UtcNow + timeout.Value;

        while (DateTime.UtcNow < end)
        {
            if (reader.TryReadRaw(Poll, out input))
            {
                return true;
            }

            StopOnEscape();
        }

        input = [];
        return false;
    }

    private void StopOnEscape()
    {
        if (console.TryReadKey(out var key) && key == ConsoleKey.Escape)
        {
            throw new OperationCanceledException();
        }
    }

    // ---------------------------------------------------------------------------------------
    // Step 2: does the device show anything, and which way round. Until this is known the
    // keys can only show colors, so two lines on the computer say what the colors mean.
    // ---------------------------------------------------------------------------------------

    private bool FindImages()
    {
        var candidates = ImageCandidates().ToList();
        var tried = 0;

        Begin("Images", "There are three ways to send an image to a Stream Deck. This finds the one this device understands, and then how an image has to be turned so that it is upright.");

        foreach (var (protocol, size) in candidates)
        {
            tried++;
            Screen.Protocol = protocol;
            Screen.Size = size;
            Screen.Orientation = Orientation.All[0];

            var name = $"{ProbeDrivers.Describe(protocol)}, {size} x {size} pixels";

            // As little as possible is sent in a way that may be the wrong one: one image for
            // one key, and no other command. Nobody knows what a device does with reports it
            // does not understand.
            if (!Screen.ShowKey(Screen.Grid.Count / 2, Canvas.Solid(size, new Rgb(255, 0, 255))))
            {
                Add("Images", $"not taken by the device: {name}", target.LastError);
                continue;
            }

            if (!AskIfPink($"Way {tried} of {candidates.Count} to send an image, tried on one key: {name}."))
            {
                Add("Images", $"nothing to see with: {name}");
                continue;
            }

            // Only now, with a way that is known to fit, other commands are sent.
            imagesWork = true;
            Screen.SetBrightness(100);

            var items = Orientation.All
                .Select((o, index) => new Item(new Canvas(size, size).Text("F", Rgb.White).Frame(2, Rgb.White), $"F{index}", o))
                .ToList();

            var chosen = Choose(
                $"Images work with: {name}.\n\n" +
                "Press the key that shows the letter F the right way round.\n\n" +
                "BLUE key: show other keys.\n" +
                "RED key: no key shows it right.",
                items
            );

            if (chosen == None)
            {
                Add("Images", $"colors but no readable letter with: {name}");
                continue;
            }

            Screen.Orientation = Orientation.All[chosen];
            textWorks = true;

            Add("Images", name);
            Add("Image orientation", $"before it goes to the driver, an image has to be {Screen.Orientation}");

            return true;
        }

        Stop("Images", "no way the probe knows showed an image");
        return false;
    }

    private IEnumerable<(ImageProtocol Protocol, int Size)> ImageCandidates()
    {
        // What the device says about itself first, then what the library has, then the rest.
        var sizes = new List<int>();

        if (Facts.UnitInformation is { KeyWidth: > 0 and <= 512 } unit)
        {
            sizes.Add(unit.KeyWidth);
        }

        if (Facts.KnownKeySize > 0)
        {
            sizes.Add(Facts.KnownKeySize);
        }

        var main = sizes.Concat([96, 72, 120, 112, 144]).Distinct().Select(s => (ImageProtocol.MainJpeg, s));
        var mini = sizes.Concat([80, 72]).Distinct().Select(s => (ImageProtocol.MiniBmp, s));

        var original = sizes.Concat([72]).Distinct().Select(s => (ImageProtocol.OriginalBmp, s));

        // A device that takes reports of more than 1024 bytes is of the kind of the first Stream
        // Deck, and nothing else is tried on it before: an image in a protocol a device does
        // not know can show as stripes, which is easily taken for an image.
        if (Facts.OutputReportLength > 1024)
        {
            return original.Concat(mini).Concat(main);
        }

        // Reports as short as the ones of the first Mini only come from the Mini family.
        return Facts.FeatureReportLength is > 0 and < 32 ? mini.Concat(main).Concat(original) : main.Concat(mini).Concat(original);
    }

    private bool AskIfPink(string way)
    {
        Say(
            way + "\n\n" +
            "Look at the device: is ONE of its keys PINK now, all over?\n" +
            "Stripes, noise or a key that is only partly pink mean NO.\n\n" +
            "YES: press any key on the device.\n" +
            "NO:  press N on the keyboard."
        );

        Settle();
        PageShown?.Invoke(new Dictionary<string, int> { ["PINK"] = 0 });

        while (true)
        {
            if (reader.WaitForKeyDown(Poll) is not null)
            {
                return true;
            }

            if (console.TryReadKey(out var key))
            {
                if (key == ConsoleKey.N)
                {
                    return false;
                }

                if (key == ConsoleKey.Escape)
                {
                    throw new OperationCanceledException();
                }
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // From here on: questions and answers on the keys.
    // ---------------------------------------------------------------------------------------

    private void FindImageSize()
    {
        Begin("Image size", "An image that is too large is cut off, and one that is too small leaves an edge free or is blown up. This finds the size at which a key shows all of an image, pixel for pixel.");

        var items = KeySizes
            .Select(s => new Item(new Canvas(s, s).Frame(2, Rgb.White).Text($"{s}", Rgb.White), $"{s}"))
            .ToList();

        var chosen = Choose("Press the key with a sharp number in its middle and a thin white frame all around.", items, "NONE");

        if (chosen == None)
        {
            Add("Image size", $"can't tell; the probe went on with {Screen.Size} x {Screen.Size}");
            return;
        }

        Screen.Size = KeySizes[chosen];

        var notes = new List<string>();

        if (Facts.UnitInformation is { } unit)
        {
            notes.Add(unit.KeyWidth == Screen.Size ? "as the device says in report 0x08" : $"DIFFERENT: the device says {unit.KeyWidth} x {unit.KeyHeight} in report 0x08");
        }

        if (Facts.KnownKeySize > 0 && Facts.KnownKeySize != Screen.Size)
        {
            notes.Add($"DIFFERENT: the library has {Facts.KnownKeySize}");
        }

        Add("Image size", $"{Screen.Size} x {Screen.Size} pixels", string.Join("; ", notes));
    }

    private void CheckKeyNumbers()
    {
        var grid = Screen.Grid;

        // The key that was pressed last comes last, so a late press is not taken for the first answer.
        var positions = new[] { 0, grid.Count - 1, grid.Count / 2, grid.CountX - 1, grid.Count - grid.CountX }.Distinct().OrderBy(p => p == lastPressed).ToList();
        var wrong = new List<string>();

        Begin("Key numbers", "A device can number its keys for images in another way than for presses. This checks that an image goes to the key that reports the press.");
        Say("Press the key that says PRESS.");
        Screen.Fill(Rgb.Black);

        foreach (var position in positions)
        {
            Screen.ShowKey(position, new Canvas(Screen.Size, Screen.Size).Fill(Rgb.White).Text("PRESS", Rgb.Black));

            // No pause here: the key to press is somewhere else each time, and it is read at once.
            reader.Forget();
            PageShown?.Invoke(new Dictionary<string, int> { ["PRESS"] = position });

            var pressed = WaitForPosition();

            if (pressed != position)
            {
                wrong.Add($"image sent to key {grid.DeviceIndex(position)}, but key {grid.DeviceIndex(pressed)} was pressed");
            }

            Screen.ShowKey(position, Canvas.Solid(Screen.Size, Rgb.Black));
        }

        Add(
            "Key numbers for images",
            wrong.Count == 0 ? "the same as in the reports" : "NOT the same as in the reports",
            string.Join("; ", wrong)
        );
    }

    /// <summary>
    /// Lets a moment pass after the keys changed and forgets what was pressed until then:
    /// a finger that was already on its way does not answer a question nobody has read.
    /// </summary>
    private void Settle()
    {
        console.Wait(TimeSpan.FromMilliseconds(250));
        reader.Forget();
    }

    private void WaitForStart(Start start, int size)
    {
        // Not where the last key was pressed, so a late press does not start anything.
        var at = lastPressed == 0 ? Screen.Grid.Count / 2 : 0;

        start.Prepare?.Invoke();
        Say(start.Say);

        for (var position = 0; position < Screen.Grid.Count; position++)
        {
            Screen.ShowKey(position, position == at ? Label(size, start.Text, Rgb.DarkBlue) : Canvas.Solid(size, Rgb.Black));
        }

        Settle();
        PageShown?.Invoke(new Dictionary<string, int> { [StartKey] = at });

        while (WaitForPosition() != at)
        {
            // Only the one key starts it.
        }
    }

    private int WaitForPosition()
    {
        while (true)
        {
            if (reader.WaitForKeyDown(Poll) is { } index && Screen.Grid.Position(index) is { } position)
            {
                lastPressed = position;
                return position;
            }

            StopOnEscape();
        }
    }

    private void CheckColors()
    {
        var size = Screen.Size;

        Begin("Colors", "Some devices want red and blue the other way round. This checks that colors arrive as they were sent.");

        var chosen = Choose(
            "Do the names on the three colored keys fit their colors?",
            [
                new Item(Label(size, "RED", Rgb.Red), null),
                new Item(new Canvas(size, size).Fill(Rgb.Green).Text("GREEN", Rgb.Black), null),
                new Item(Label(size, "BLUE", Rgb.Blue), null),
                new Item(Label(size, "NAMES\nFIT", Rgb.DarkGreen), "FIT"),
                new Item(Label(size, "NAMES\nWRONG", Rgb.Gray), "WRONG"),
            ]
        );

        Add("Colors", chosen switch { 3 => "right", 4 => "WRONG: the colors are swapped", _ => "can't tell" });
    }

    private void CheckBrightness()
    {
        var size = Screen.Size;

        Begin("Brightness", "The command for the brightness is not the same for all devices. This checks that the one the probe took for this device works.");

        var chosen = Choose(
            "Did the device get darker when you pressed the key?",
            [
                new Item(Canvas.Solid(size, Rgb.White), null),
                new Item(Label(size, "DARK\nNOW", Rgb.DarkGreen), "DARK"),
                new Item(Label(size, "SAME", Rgb.Gray), "SAME"),
            ],
            action: () => Screen.SetBrightness(10),
            start: new Start("MAKE\nDARK", "Press the key MAKE DARK and watch the device: it should get darker.", Prepare: MakeBrightAgain)
        );

        MakeBrightAgain();

        Add("Brightness", chosen switch { 1 => "works", 2 => "NO change to see", _ => "can't tell" });
    }

    /// <summary>
    /// Back to full brightness without a flash: the keys are made black first, so the old
    /// picture is not seen bright for a moment before the next one is drawn.
    /// </summary>
    private void MakeBrightAgain()
    {
        Screen.Fill(Rgb.Black);
        console.Wait(TimeSpan.FromMilliseconds(80));
        Screen.SetBrightness(100);
        console.Wait(TimeSpan.FromMilliseconds(80));
    }

    private void CheckLogo()
    {
        var size = Screen.Size;

        Begin("Logo", "The library shows the logo of the device when an application lets go of it. This checks that the command for it works.");

        var chosen = Choose(
            "Did the device show its logo (the picture it shows when it is plugged in)?",
            [
                new Item(Label(size, "LOGO\nSEEN", Rgb.DarkGreen), "SEEN"),
                new Item(Label(size, "NO\nLOGO", Rgb.Gray), "NO"),
            ],
            action: () => Screen.ShowLogo(),
            start: new Start("SHOW\nLOGO", "Press the key SHOW LOGO: the device should show its logo, the picture it shows when it is plugged in.", HidesKeys: true)
        );

        Add("Logo", chosen switch { 0 => "works", 1 => "NO logo to see", _ => "can't tell" });
    }

    // ---------------------------------------------------------------------------------------
    // Buttons that are no keys, like the two touch buttons of the Stream Deck Neo. A device
    // of the main protocol says in every key report how many buttons it has, and reports them
    // after its keys. They show nothing, so the keys say what was seen.
    // ---------------------------------------------------------------------------------------

    private void CheckOtherButtons()
    {
        const string step = "Other buttons";

        var grid = Screen.Grid;
        var size = Screen.Size;
        var more = (reader.Format?.Count ?? 0) - grid.Count;

        if (more <= 0)
        {
            return;
        }

        // Not where the last key was pressed, so a late press does not end it.
        var done = lastPressed == grid.Count - 1 ? 0 : grid.Count - 1;
        var counter = done == 0 ? 1 : 0;

        Begin("Other buttons", "Some devices have buttons that are no keys, like the two touch buttons of the Stream Deck Neo. The device reports them like keys, but they show no image. This finds which numbers they have.");

        Say(
            $"The device reports {more} more buttons than it has keys.\n\n" +
            "Touch or press everything on the device that is not a key and not a dial, for example touch buttons next to a small screen.\n" +
            "One after the other, from LEFT to RIGHT. The key SEEN counts them.\n\n" +
            "Then press DONE. (The device has nothing like that? Press DONE at once.)"
        );

        Screen.Fill(Rgb.Black);
        Screen.ShowKey(counter, Label(size, "SEEN\n0", Rgb.DarkBlue));
        Screen.ShowKey(done, Label(size, "DONE", Rgb.DarkGreen));

        Settle();
        PageShown?.Invoke(new Dictionary<string, int> { ["BUTTONS"] = counter, ["DONE"] = done });

        while (true)
        {
            if (reader.WaitForKeyDown(Poll) is { } index)
            {
                if (grid.Position(index) is { } position)
                {
                    lastPressed = position;

                    if (position == done)
                    {
                        break;
                    }
                }
                else if (!otherButtons.Contains(index))
                {
                    otherButtons.Add(index);
                    Screen.ShowKey(counter, Label(size, $"SEEN\n{otherButtons.Count}", Rgb.DarkBlue));
                }
            }

            StopOnEscape();
        }

        var result = otherButtons.Count == 0
            ? "none was used"
            : $"{otherButtons.Count}, with the numbers {string.Join(", ", otherButtons)} in the key reports (in the order they were used, which should be from left to right)";

        Add(step, result, $"the key reports have room for {more} more buttons than keys");
    }

    private void CheckButtonLights()
    {
        const string step = "Lights of the other buttons";

        if (otherButtons.Count == 0)
        {
            return;
        }

        if (Screen.Protocol != ImageProtocol.MainJpeg)
        {
            Add(step, "not tried: only the main protocol has a command for them");
            return;
        }

        Begin("Lights of the other buttons", "A button that is no key can have a light of one color. This checks that the command for it works on this device, and that each color goes to the right button.");

        var size = Screen.Size;
        var colors = new (Rgb Color, string Name)[] { (Rgb.Red, "RED"), (Rgb.Green, "GREEN"), (Rgb.Blue, "BLUE") };

        var said = string.Join(", ", otherButtons.Select((_, index) => $"number {index + 1} {colors[index % colors.Length].Name}"));
        var wanted = $"In the order you used them just now, the buttons that are no keys should light up like this: {said}.";

        var chosen = Choose(
            $"Did the buttons light up like that? {wanted}",
            [
                new Item(Label(size, "AS\nSAID", Rgb.DarkGreen), "LIT"),
                new Item(Label(size, "OTHER\nCOLOR", Rgb.Gray), "MIXED"),
                new Item(Label(size, "NO\nLIGHT", Rgb.Gray), "UNLIT"),
            ],
            action: () =>
            {
                for (var index = 0; index < otherButtons.Count; index++)
                {
                    Screen.ShowButtonColor(otherButtons[index], colors[index % colors.Length].Color);
                }
            },
            start: new Start("LIGHT\nUP", $"Press the key LIGHT UP and look at the buttons that are no keys. {wanted}")
        );

        foreach (var button in otherButtons)
        {
            Screen.ShowButtonColor(button, Rgb.Black);
        }

        const string command = "\"Fill Button with Color\" (feature report 03 06, then the number of the button, red, green, blue)";

        var result = chosen switch
        {
            0 => $"work with {command}",
            1 => $"light up with {command}, but NOT in the colors or at the buttons that were sent",
            2 => $"NO light to see with {command}",
            _ => "can't tell",
        };

        Add(step, result, "the probe made them dark again");
    }

    private void CollectOtherInput()
    {
        var before = reader.OtherReports.Count;
        var size = Screen.Size;

        Begin("Other input", "Dials and touch screens send reports of their own. All of them are kept in the report, so that it can be seen how this device says what was turned, pushed or touched.");

        var chosen = Choose(
            (otherButtons.Count > 0 ? "Use everything else on the device that is not a key" : "Use everything on the device that is not a key") +
            ": turn and push each dial, touch and swipe each screen. Then press DONE.",
            [
                new Item(Label(size, "DONE", Rgb.DarkGreen), "DONE"),
                new Item(Label(size, "KEYS\nONLY", Rgb.Gray), "ONLY"),
            ]
        );

        var count = reader.OtherReports.Count - before;

        Add(
            "Other input",
            chosen switch { 0 => $"{count} reports, see the end of this file", 1 => otherButtons.Count > 0 ? "nothing else" : "the device has nothing but keys", _ => "can't tell" },
            chosen == 1 && count > 0 ? $"but {count} reports came that are no key reports" : string.Empty
        );
    }

    private void FindOtherScreens()
    {
        var size = Screen.Size;

        if (Screen.Protocol != ImageProtocol.MainJpeg)
        {
            Add("Other screens", "not tried: only the main protocol has commands for them");
            return;
        }

        Begin("Other screens", "A touch strip or a small info screen takes its image with another command than the keys, and in its own size. This finds the command and the size that fill it.");

        var has = Choose(
            "Does the device have a screen that is not a key, like a strip or a small info screen?",
            [
                new Item(Label(size, "OTHER\nLCD\nTOO", Rgb.DarkGreen), "TOO"),
                new Item(Label(size, "KEYS\nONLY", Rgb.Gray), "ONLY"),
            ]
        );

        if (has != 0)
        {
            Add("Other screens", has == 1 ? "none" : "can't tell");
            return;
        }

        var candidates = new List<(WindowUpdateCommand Command, int Width, int Height, string Name)>
        {
            (WindowUpdateCommand.PartialWindow, 800, 100, "command 0x0C (as the Stream Deck +)"),
            (WindowUpdateCommand.PartialWindow, 1200, 100, "command 0x0C (as the Stream Deck + XL)"),
            (WindowUpdateCommand.FullWindow, 248, 58, "command 0x0B (as the Stream Deck Neo)"),
        };

        // What the device says about itself first: the Stream Deck + and the Neo have the size of this screen in report 0x08.
        if (Facts.UnitInformation is { WindowWidth: > 0, WindowHeight: > 0 } unit)
        {
            var said = candidates.Where(c => c.Width == unit.WindowWidth && c.Height == unit.WindowHeight).ToList();

            if (said.Count == 0)
            {
                said =
                [
                    (WindowUpdateCommand.PartialWindow, unit.WindowWidth, unit.WindowHeight, "command 0x0C (the size is from report 0x08)"),
                    (WindowUpdateCommand.FullWindow, unit.WindowWidth, unit.WindowHeight, "command 0x0B (the size is from report 0x08)"),
                ];
            }

            candidates = [.. said, .. candidates.Except(said)];
        }

        (WindowUpdateCommand Command, int Width, int Height)? partly = null;
        var number = 0;

        foreach (var (command, width, height, name) in candidates)
        {
            // Each try has its own number: a screen keeps what an earlier try left on it, and a try that
            // shows nothing must not be taken for the one before it.
            number++;

            var image = new Canvas(width, height).Fill(Rgb.DarkBlue).Frame(4, Rgb.White).Text($"LCD {number}", Rgb.White);

            var chosen = Choose(
                $"Look at the other screen. Does it show LCD {number} now, and is all of it blue, with a white frame all around and LCD {number} in its middle?\n" +
                "(The text may be upside down or mirrored; that is asked later.)\n\n" +
                "ALL OF IT:  yes, with the frame at all four sides.\n" +
                $"ONLY PART:  LCD {number} or its blue is there, but a part of the frame is missing or a part of the screen shows something else.\n" +
                $"NOT THERE:  the screen did not change, or it shows another number than {number}.",
                [
                    new Item(Label(size, "ALL\nOF IT", Rgb.DarkGreen), "FULL"),
                    new Item(Label(size, "ONLY\nPART", Rgb.Gray), "PART"),
                    new Item(Label(size, "NOT\nTHERE", Rgb.Gray), "DARK"),
                ],
                action: () => Screen.ShowWindow(command, image)
            );

            if (chosen == 1)
            {
                partly ??= (command, width, height);
            }

            var result = chosen switch { 0 => "fills the screen", 1 => "fills a part of the screen", 2 => "shows nothing", _ => "can't tell" };
            Add("Other screens", $"{width} x {height} pixels with {name}: {result}");

            if (chosen == 0)
            {
                // The image was sent as it is. That it fills the screen does not say that it is the right way round.
                window = new Window(command, width, height, FindWindowOrientation(command, width, height) ?? default);
                return;
            }
        }

        // Nothing filled the screen. What filled a part of it still says how images are turned and where the screen is.
        if (partly is { } part)
        {
            Add("Other screens", $"the probe went on with {part.Width} x {part.Height} pixels, the first that filled a part of the screen");
            window = new Window(part.Command, part.Width, part.Height, FindWindowOrientation(part.Command, part.Width, part.Height) ?? default);
        }
    }

    /// <summary>
    /// Shows a text on the other screen, turned and mirrored in one way after the other, until
    /// the person says that it can be read.
    /// </summary>
    /// <returns>How an image has to be turned, or null if the person can't tell.</returns>
    private Orientation? FindWindowOrientation(WindowUpdateCommand command, int width, int height)
    {
        const string step = "Other screen orientation";

        var size = Screen.Size;
        var image = new Canvas(width, height).Fill(Rgb.DarkBlue).Frame(4, Rgb.White).Text("LCD", Rgb.White);
        var all = Orientation.All.ToList();

        // Most likely first: as the images of the keys. Then the ways that keep the shape of the image.
        var order = all
            .OrderBy(o => o != Screen.Orientation)
            .ThenBy(o => o.QuarterTurns % 2)
            .ThenBy(o => o.IsMirrored)
            .ToList();

        Begin("Other screen orientation", "That an image fills the screen does not say that it is the right way round. This finds how an image has to be turned so that it can be read there.");

        var tries = -1;

        while (true)
        {
            tries++;

            var orientation = order[tries % order.Count];

            Screen.ShowWindow(command, image, orientation);

            var chosen = Choose(
                "Look at the other screen again: can LCD be read there the normal way? Not upside down, not on its side, not mirrored.\n\n" +
                "READS WELL:  yes.\n" +
                "TURN IT:     no. The screen then shows it in another way; press it until LCD reads well.\n" +
                $"(Way {(tries % order.Count) + 1} of {order.Count}. After the last one the first comes again. Some ways may show nothing.)",
                [
                    new Item(Label(size, "READS\nWELL", Rgb.DarkGreen), $"UPRIGHT{all.IndexOf(orientation)}"),
                    new Item(Label(size, "TURN\nIT", Rgb.DarkBlue), "TURN"),
                ]
            );

            if (chosen == 0)
            {
                Add(
                    step,
                    $"before it is sent, an image has to be {orientation}",
                    orientation == Screen.Orientation ? "the same as the images of the keys" : $"DIFFERENT: the images of the keys have to be {Screen.Orientation}"
                );

                return orientation;
            }

            if (chosen != 1)
            {
                Add(step, "can't tell");
                return null;
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // The whole screen. Most devices have one screen behind all keys, and the main protocol
    // has a command that draws on all of it, also where the frame between the keys hides it.
    // With it the place of a key on the screen can be measured, and so the gaps: a line is
    // drawn on the whole screen, and on one key the same line is drawn as a key image. The
    // two are in line when the key is where it is believed to be.
    // ---------------------------------------------------------------------------------------

    private void FindPanel()
    {
        const string step = "Whole screen image";

        var grid = Screen.Grid;
        var size = Screen.Size;

        if (Screen.Protocol != ImageProtocol.MainJpeg || grid.CountX < 2 || grid.CountY < 2)
        {
            Add(step, "not tried: only the main protocol has a command for it, and the test needs two rows and two columns");
            return;
        }

        // What the device says first, then the screens Elgato builds that are large enough for the keys.
        var candidates = new List<(int Width, int Height)>();

        if (Facts.UnitInformation is { ScreenWidth: > 0, ScreenHeight: > 0 } unit)
        {
            candidates.Add((unit.ScreenWidth, unit.ScreenHeight));
        }

        candidates.AddRange(
            new[] { (480, 272), (480, 320), (800, 480), (1024, 600), (1280, 800) }
                .Where(c => c.Item1 >= grid.CountX * size && c.Item2 >= grid.CountY * size && !candidates.Contains(c)));

        Begin("Whole screen", "Most devices have one large screen behind all keys. If the device takes one image for all of it, the places of the keys and of other screens can be measured exactly afterwards.");

        WaitForStart(new Start("WHOLE\nSCREEN", "Next: one image for the whole screen behind the keys, if the device can do that."), size);

        foreach (var (width, height) in candidates)
        {
            // Arrows all over the screen that point to its top left corner. Nothing is known about where the keys
            // are on the screen (the Neo and the + have more below them), so no single place can be marked for one
            // key; but every key shows an arrow or two, wherever it is.
            var image = new Canvas(width, height).Fill(Rgb.DarkGreen);
            var cell = size * 2 / 3;
            var margin = cell / 5;
            var thickness = Math.Max(3, cell / 12);

            for (var top = 0; top < height; top += cell)
            {
                for (var left = 0; left < width; left += cell)
                {
                    var (tipX, tipY) = (left + margin, top + margin);

                    image
                        .Line(left + cell - margin, top + cell - margin, tipX, tipY, thickness, Rgb.White)
                        .Line(tipX, tipY, tipX + (cell * 2 / 5), tipY, thickness, Rgb.White)
                        .Line(tipX, tipY, tipX, tipY + (cell * 2 / 5), thickness, Rgb.White);
                }
            }

            Screen.Fill(Rgb.Black);
            Screen.ShowPanel(image, new Orientation(0, false));

            if (AskForWhiteCorner(width, height) is { } orientation)
            {
                panel = (width, height, orientation);
                Add(step, $"works: {width} x {height} pixels with command 0x08, {orientation}", "the library does not use this command");
                return;
            }
        }

        Add(step, "does not work with " + string.Join(", ", candidates.Select(c => $"{c.Width} x {c.Height}")));
    }

    /// <summary>
    /// Asks for the corner the arrows of the image point to.
    /// </summary>
    /// <returns>How an image has to be turned to be upright, or null if the image is not seen.</returns>
    /// <exception cref="OperationCanceledException">ESC was pressed.</exception>
    private Orientation? AskForWhiteCorner(int width, int height)
    {
        var grid = Screen.Grid;

        Say(
            "Look at the device: are ALL its keys green now, with white arrows that all point the same way, to one of its corners?\n" +
            "(Other parts of the device may be green with arrows too. Only the keys count.)\n\n" +
            "YES: press the key in the corner the arrows point to.\n" +
            "NO:  press N on the keyboard."
        );

        Settle();
        PageShown?.Invoke(new Dictionary<string, int> { [$"PANEL:{width}:{height}"] = 0 });

        while (true)
        {
            if (reader.WaitForKeyDown(Poll) is { } index && grid.Position(index) is { } position)
            {
                lastPressed = position;

                var isRight = position % grid.CountX == grid.CountX - 1;
                var isBottom = position / grid.CountX == grid.CountY - 1;

                // Only a corner says how the image is turned.
                if ((isRight || position % grid.CountX == 0) && (isBottom || position / grid.CountX == 0))
                {
                    // The arrows are sent pointing to the top left. To the other side: mirrored. To the bottom: turned upside down, which also changes the side.
                    return new Orientation(isBottom ? 2 : 0, isBottom != isRight);
                }
            }

            if (console.TryReadKey(out var key))
            {
                if (key == ConsoleKey.N)
                {
                    return null;
                }

                if (key == ConsoleKey.Escape)
                {
                    throw new OperationCanceledException();
                }
            }
        }
    }

    private void MeasurePositions()
    {
        var grid = Screen.Grid;
        var size = Screen.Size;

        if (panel is not { } known)
        {
            return;
        }

        Begin("Keys on the screen", "The library has to know how wide the gaps between the keys are, so that a picture that goes over several keys is cut at the right places. This measures where the keys are on the whole screen.");

        var chosen = Choose(
            "The device can draw on its whole screen. With that, the places of the keys can be measured exactly: about 12 small questions for each of four places.",
            [
                new Item(Label(size, "EXACT\nTEST", Rgb.DarkGreen), "POSITIONS"),
                new Item(Label(size, "SKIP", Rgb.Gray), "SKIP"),
            ],
            NoneKey
        );

        if (chosen != 0)
        {
            Add("Keys on the screen", "not measured");
            return;
        }

        var ends = new List<(bool IsAcross, int Slack, double First, double Last)>();

        foreach (var isAcross in new[] { true, false })
        {
            var name = isAcross ? "Columns on the screen" : "Rows on the screen";
            var count = isAcross ? grid.CountX : grid.CountY;
            var slack = (isAcross ? known.Width : known.Height) - (count * size);

            if (slack <= 0)
            {
                Add(name, slack == 0 ? "no gaps: the keys fill the screen" : "not measured: the keys do not fit on a screen of that size");
                continue;
            }

            var first = MeasurePosition(isAcross, 0, slack);
            var last = MeasurePosition(isAcross, count - 1, slack);

            // The drawings differ by whole pixels, so nothing is known more exactly than half a pixel.
            var (firstLow, firstHigh) = (first.Range().Low - 0.5, first.Range().High + 0.5);
            var (lastLow, lastHigh) = (last.Range().Low - 0.5, last.Range().High + 0.5);
            var answers = first.Count + last.Count;
            var picks = $"from {answers} answers: {first.AgainstCount + last.AgainstCount} against it, {first.SameCount + last.SameCount} times no difference";

            if (firstHigh - firstLow > size / 4 || lastHigh - lastLow > size / 4)
            {
                Add(name, $"not measured: the answers do not say enough ({picks})");
                continue;
            }

            // Where the last one begins, counted like the first: the keys before it and what is between them.
            var shift = (count - 1) * size;
            var steps = count - 1;
            var axis = isAcross ? "x" : "y";

            var places = string.Create(
                CultureInfo.InvariantCulture,
                $"the first begins at {axis} = {first.Mean:0.#} ({firstLow:0.#} to {firstHigh:0.#}), the last at {axis} = {last.Mean + shift:0.#} ({lastLow + shift:0.#} to {lastHigh + shift:0.#})");

            var gap = string.Create(
                CultureInfo.InvariantCulture,
                $"gap {(last.Mean - first.Mean) / steps:0.0} pixels, between {(lastLow - firstHigh) / steps:0.0} and {(lastHigh - firstLow) / steps:0.0}");

            var libraryGap = isAcross ? Facts.KnownGapX : Facts.KnownGapY;

            Add(name, $"{places}: {gap} ({picks})", Facts.KnownToLibraryAs.Length > 0 ? $"the library has a gap of {libraryGap}" : string.Empty);
            ends.Add((isAcross, slack, first.Mean, last.Mean));
        }

        MeasureEveryPosition(ends);
    }

    private void SayHowToAlign(bool isAcross)
    {
        Say(
            (isAcross ? "One line runs from top to bottom over a column of keys." : "One line runs from left to right over a row of keys.") +
            " On the key with the gray frame, its part is drawn in two ways, 1 and 2.\n\n" +
            "OTHER:  shows the other drawing. Go back and forth as often as you like.\n" +
            "TAKE:   takes the drawing you see now, if the line on the framed key is more exactly in line with the line on the keys next to it.\n" +
            "SAME:   you see no difference."
        );
    }

    /// <summary>
    /// Measures the columns and rows between the first and the last, if the person wants that:
    /// the gaps of a device are not always all the same.
    /// </summary>
    /// <param name="ends">For each direction that was measured: the pixels that are not under a key before the first and before the last.</param>
    private void MeasureEveryPosition(List<(bool IsAcross, int Slack, double First, double Last)> ends)
    {
        var grid = Screen.Grid;
        var size = Screen.Size;

        ends = [.. ends.Where(e => (e.IsAcross ? grid.CountX : grid.CountY) > 2)];

        if (ends.Count == 0)
        {
            return;
        }

        var chosen = Choose(
            "The first and the last are known now. The columns and rows between them can be measured too, in case the gaps are not all the same: about 8 small questions for each.",
            [
                new Item(Label(size, "EVERY\nKEY", Rgb.DarkGreen), "ALL"),
                new Item(Label(size, "SKIP", Rgb.Gray), "SKIP"),
            ],
            NoneKey
        );

        if (chosen != 0)
        {
            return;
        }

        foreach (var (isAcross, slack, first, last) in ends)
        {
            var count = isAcross ? grid.CountX : grid.CountY;
            var places = new List<int> { (int)Math.Round(first) };

            SayHowToAlign(isAcross);

            for (var index = 1; index < count - 1; index++)
            {
                // Expected where equal gaps would put it; the answers say how far it is from there.
                var estimate = MeasurePosition(isAcross, index, slack, first + ((last - first) * index / (count - 1)));
                places.Add((int)Math.Round(estimate.Mean) + (index * size));
            }

            places.Add((int)Math.Round(last) + ((count - 1) * size));

            var gaps = places.Skip(1).Select((place, index) => place - places[index] - size);

            Add(
                isAcross ? "Every column on the screen" : "Every row on the screen",
                $"they begin at {(isAcross ? "x" : "y")} = {string.Join(", ", places)}; the gaps are {string.Join(", ", gaps)}");
        }
    }

    /// <summary>
    /// Finds where a column or a row of keys begins on the screen, to about ten pixels.
    /// </summary>
    /// <returns>How many pixels that are not under a key are before this column or row.</returns>
    private double FindPositionRoughly(bool isAcross, int index, int slack, List<int> controls)
    {
        var size = Screen.Size;

        var which = (isAcross, index == 0) switch
        {
            (true, true) => "the column of keys on the LEFT",
            (true, false) => "the column of keys on the RIGHT",
            (false, true) => "the TOP row of keys",
            (false, false) => "the BOTTOM row of keys",
        };

        // The middle of the keys is somewhere between these two.
        var low = (index * size) + (size / 2);
        var middle = FindMiddleRoughly(isAcross, low, low + slack, which, controls, $"{(isAcross ? "X" : "Y")}:{index}");

        return Math.Clamp(middle - (size / 2.0) - (index * size), 0, slack);
    }

    /// <summary>
    /// Finds the middle of something that is seen on the screen, with questions that need no
    /// exact look: the screen is white up to a place and black after it, and the person says
    /// whether more white or more black is seen. The place moves until it is in the middle.
    /// </summary>
    /// <param name="isAcross">True to look for the place from left to right, false from top to bottom.</param>
    /// <param name="low">The first place the middle can be.</param>
    /// <param name="high">The last place the middle can be.</param>
    /// <param name="which">What to look at, as the person is told.</param>
    /// <param name="controls">The positions of the keys for the two answers.</param>
    /// <param name="name">The name of what is looked for, for tests.</param>
    private double FindMiddleRoughly(bool isAcross, int low, int high, string which, IReadOnlyList<int> controls, string name)
    {
        var size = Screen.Size;
        var (width, height, orientation) = panel!.Value;

        Say(
            $"The screen is white on one side and black on the other. Look only at {which}:\n\n" +
            "MORE WHITE:  more than half of it is white.\n" +
            "MORE BLACK:  more than half of it is black."
        );

        while (high - low > 8)
        {
            var at = (low + high) / 2;
            var image = new Canvas(width, height);

            _ = isAcross ? image.FillRect(0, 0, at, height, Rgb.White) : image.FillRect(0, 0, width, at, Rgb.White);

            Screen.ShowPanel(image, orientation);
            Screen.ShowKey(controls[0], Label(size, "MORE\nWHITE", Rgb.Gray));
            Screen.ShowKey(controls[1], Label(size, "MORE\nBLACK", Rgb.DarkBlue));

            Settle();
            PageShown?.Invoke(new Dictionary<string, int>
            {
                ["WHITE"] = controls[0],
                ["BLACK"] = controls[1],
                [$"HALF:{name}:{at}"] = controls[0],
            });

            var pressed = WaitForPosition();

            // More white: the middle is before the place where the white ends.
            if (pressed == controls[0])
            {
                high = at;
            }
            else if (pressed == controls[1])
            {
                low = at;
            }
        }

        return (low + high) / 2.0;
    }

    // ---------------------------------------------------------------------------------------
    // A screen that is not a key, like the strip of the Stream Deck +, is a part of the same
    // whole screen. Where it is can be measured like the keys, if only a part of it can be
    // drawn: a line on the whole screen, and the same line on one half of the other screen.
    // ---------------------------------------------------------------------------------------

    private void MeasureWindow()
    {
        const string step = "Other screen on the whole screen";

        var grid = Screen.Grid;
        var size = Screen.Size;

        if (panel is not { } whole || window is not { } part || grid.Count < 3)
        {
            return;
        }

        // A line on the whole screen can only be compared with a line on the other screen if a part of that
        // screen can be drawn, and the other part keeps what the whole screen shows.
        var canDrawPart = part.Command == WindowUpdateCommand.PartialWindow && part.Orientation == default;

        Begin("Other screen on the whole screen", "The library has to know where the other screen is next to the keys, so that a picture that goes over the keys and that screen fits together. This finds its place on the whole screen.");

        var chosen = Choose(
            canDrawPart
                ? "The other screen is a part of the whole screen too. Where it is can be measured the same way."
                : "The other screen is a part of the whole screen too. Where it is can be found with about 25 simple questions.",
            [
                new Item(Label(size, "OTHER\nLCD\nTEST", Rgb.DarkGreen), "WINDOW"),
                new Item(Label(size, "SKIP", Rgb.Gray), "SKIP"),
            ],
            NoneKey
        );

        if (chosen != 0)
        {
            Add(step, "not measured");
            return;
        }

        var controls = Enumerable.Range(grid.Count - 3, 3).ToList();
        var places = new List<string>();

        if (!canDrawPart)
        {
            MeasureWindowEdges(step, part);
            return;
        }

        foreach (var isAcross in new[] { true, false })
        {
            var axis = isAcross ? "x" : "y";
            var extent = isAcross ? part.Width : part.Height;
            var slack = (isAcross ? whole.Width : whole.Height) - extent;

            if (slack < 0)
            {
                places.Add($"{axis} not measured: it is larger than the whole screen");
                continue;
            }

            // A screen that is as wide as the whole screen should begin at 0. That is measured
            // too and not taken for granted, so the estimate has room on both sides: it counts
            // from "margin" pixels before the whole screen.
            const int margin = 32;
            var name = isAcross ? "WX:0" : "WY:0";

            var middle = slack == 0
                ? extent / 2.0
                : FindMiddleRoughly(isAcross, extent / 2, (extent / 2) + slack, "the OTHER screen, not the keys", controls, name);

            var estimator = new GapEstimator(slack + (2 * margin), margin + Math.Clamp(middle - (extent / 2.0), 0, slack), 6, eyeNoise: 0.8);

            Say(
                (isAcross ? "One line runs from top to bottom over the other screen." : "One line runs from left to right over the other screen.") +
                " On one half of that screen, its part is drawn in two ways, 1 and 2.\n\n" +
                "OTHER:  shows the other drawing. Go back and forth as often as you like.\n" +
                "TAKE:   takes the drawing you see now, if the two halves of the line are more exactly in line.\n" +
                "SAME:   you see no difference."
            );

            while (!estimator.IsDone)
            {
                var (lower, higher) = estimator.NextPair(Random, extent / 4.0);
                var offsets = Random.Next(2) == 0 ? new[] { lower, higher } : [higher, lower];
                var lineAt = (int)Math.Round(estimator.Mean) - margin + (extent / 2) + Random.Next(-extent / 8, (extent / 8) + 1);

                var image = new Canvas(whole.Width, whole.Height);
                _ = isAcross ? image.FillRect(lineAt, 0, 2, whole.Height, Rgb.White) : image.FillRect(0, lineAt, whole.Width, 2, Rgb.White);
                Screen.ShowPanel(image, whole.Orientation);

                var answer = AskWhichDrawing(
                    controls,
                    shown =>
                    {
                        // The half of the other screen that begins at its corner: the upper half for a line from
                        // top to bottom, the left half for a line from left to right.
                        var at = Math.Clamp(lineAt - ((int)offsets[shown] - margin), 1, extent - 3);
                        var half = isAcross ? new Canvas(part.Width, part.Height / 2) : new Canvas(part.Width / 2, part.Height);

                        Screen.ShowWindow(part.Command, isAcross ? half.FillRect(at, 0, 2, half.Height, Rgb.White) : half.FillRect(0, at, half.Width, 2, Rgb.White));
                    },
                    shown => string.Create(CultureInfo.InvariantCulture, $"PLACE:{(isAcross ? "WX" : "WY")}:0:{offsets[shown] - margin}:{offsets[1 - shown] - margin}"),
                    controls[0]
                );

                estimator.Answer(offsets[0], offsets[1], 1, answer);
            }

            var (low, high) = estimator.Range();
            places.Add(string.Create(CultureInfo.InvariantCulture, $"{axis} = {Math.Round(estimator.Mean - margin, 1) + 0.0:0.#} ({low - margin - 0.5:0.#} to {high - margin + 0.5:0.#}, from {estimator.Count} answers)"));
        }

        Add(step, $"{part.Width} x {part.Height} pixels, it begins at {string.Join(" and ", places)}");
    }

    /// <summary>
    /// Finds which part of the whole screen is seen on the other screen, for a screen that
    /// only takes an image for all of it (like the info screen of the Neo): the whole screen
    /// is white up to a place, and the person says whether any white is seen on the other screen.
    /// </summary>
    private void MeasureWindowEdges(string step, Window part)
    {
        var (width, height, _) = panel!.Value;
        var places = new List<string>();

        Say(
            "The whole screen is white on one side and black on the other. Look only at the OTHER screen, not at the keys:\n\n" +
            "SOME WHITE:  a part of it is white, even if that is only a thin line at its edge.\n" +
            "ALL BLACK:   nothing of it is white."
        );

        foreach (var isAcross in new[] { true, false })
        {
            var axis = isAcross ? "x" : "y";
            var extent = isAcross ? part.Width : part.Height;
            var all = isAcross ? width : height;

            // White before a place is seen as soon as the place is after the first pixel of the other screen.
            var begin = FindEdge(isAcross, isWhiteFirst: true, 0, all) - 1;

            // The end is looked for only near where the size of the image puts it.
            var low = Math.Clamp(begin + extent - 9, begin, all - 1);
            var high = Math.Clamp(begin + extent + 8, low + 1, all);
            var end = FindEdge(isAcross, isWhiteFirst: false, low, high);

            var limit = (end == low + 1 && low > begin, end == high && high < all) switch
            {
                (true, _) => " or fewer",
                (_, true) => " or more",
                _ => string.Empty,
            };

            places.Add($"{axis} = {begin} to {end - 1} ({end - begin} pixels{limit})");
        }

        Add(
            step,
            $"{part.Width} x {part.Height} pixels; of the whole screen it shows {string.Join(" and ", places)}",
            "found with a whole screen that is white up to a place: good to about a pixel, and only what is seen counts"
        );
    }

    /// <summary>
    /// Finds the place where the answer changes: the whole screen is white on one side of a
    /// place, and the person says whether any white is seen on the other screen.
    /// </summary>
    /// <param name="isAcross">True to look for the place from left to right, false from top to bottom.</param>
    /// <param name="isWhiteFirst">True if the screen is white before the place, false if it is white from the place on.</param>
    /// <param name="low">A place of which the answer is taken as known: no white if the white comes first.</param>
    /// <param name="high">A place of which the other answer is taken as known.</param>
    /// <returns>The first place with the answer of <paramref name="high"/>.</returns>
    private int FindEdge(bool isAcross, bool isWhiteFirst, int low, int high)
    {
        var size = Screen.Size;
        var (width, height, orientation) = panel!.Value;
        var controls = Enumerable.Range(Screen.Grid.Count - 2, 2).ToList();

        while (high - low > 1)
        {
            var at = (low + high) / 2;
            var from = isWhiteFirst ? 0 : at;
            var length = isWhiteFirst ? at : Math.Max(width, height);
            var image = new Canvas(width, height);

            _ = isAcross ? image.FillRect(from, 0, length, height, Rgb.White) : image.FillRect(0, from, width, length, Rgb.White);

            Screen.ShowPanel(image, orientation);
            Screen.ShowKey(controls[0], Label(size, "SOME\nWHITE", Rgb.Gray));
            Screen.ShowKey(controls[1], Label(size, "ALL\nBLACK", Rgb.DarkBlue));

            Settle();
            PageShown?.Invoke(new Dictionary<string, int>
            {
                ["WHITE"] = controls[0],
                ["BLACK"] = controls[1],
                [$"EDGE:{(isAcross ? "X" : "Y")}:{(isWhiteFirst ? "BEGIN" : "END")}:{at}"] = controls[0],
            });

            int pressed;

            do
            {
                pressed = WaitForPosition();
            }
            while (!controls.Contains(pressed));

            // At "low" no white is seen if the white comes first, and white is seen if it comes last.
            if ((pressed == controls[0]) == isWhiteFirst)
            {
                high = at;
            }
            else
            {
                low = at;
            }
        }

        return high;
    }

    /// <summary>
    /// Asks until it is known where on the screen a column or a row of keys begins.
    /// </summary>
    /// <param name="isAcross">True for a column (its left edge), false for a row (its top edge).</param>
    /// <param name="index">The number of the column or the row.</param>
    /// <param name="slack">How many pixels of the screen are not under a key in that direction.</param>
    /// <param name="expected">What the answer is expected to be within a few pixels, if that is known.</param>
    /// <returns>The estimate of how many pixels that are not under a key are before this column or row.</returns>
    private GapEstimator MeasurePosition(bool isAcross, int index, int slack, double? expected = null)
    {
        var grid = Screen.Grid;
        var size = Screen.Size;
        var (width, height, orientation) = panel!.Value;

        var others = isAcross ? grid.CountY : grid.CountX;

        // The answers are on keys the line does not run over.
        var controls = Enumerable.Range(0, grid.Count)
            .Where(p => (isAcross ? p % grid.CountX : p / grid.CountX) != index)
            .TakeLast(3)
            .ToList();

        // Nothing is expected about where the keys are on the screen: a device can have more
        // on its screen than keys, like a strip below them. So it is first found roughly.
        var estimator = expected is { } near
            ? new GapEstimator(slack, near, 2, eyeNoise: 0.8, minQuestions: 5)
            : new GapEstimator(slack, FindPositionRoughly(isAcross, index, slack, controls), 6, eyeNoise: 0.8);

        if (expected is null)
        {
            SayHowToAlign(isAcross);
        }

        while (!estimator.IsDone)
        {
            var (lower, higher) = estimator.NextPair(Random, size / 4.0);
            var offsets = Random.Next(2) == 0 ? new[] { lower, higher } : [higher, lower];

            // Where the line is on the screen, and on which key of the column or row it is drawn again.
            var lineAt = (index * size) + (int)Math.Round(estimator.Mean) + (size / 2) + Random.Next(-size / 8, (size / 8) + 1);
            var other = Random.Next(others);
            var position = isAcross ? (other * grid.CountX) + index : (index * grid.CountX) + other;

            var image = new Canvas(width, height);
            _ = isAcross ? image.FillRect(lineAt, 0, 2, height, Rgb.White) : image.FillRect(0, lineAt, width, 2, Rgb.White);
            Screen.ShowPanel(image, orientation);

            var answer = AskWhichDrawing(
                controls,
                shown =>
                {
                    // If the key begins where this drawing says, its line is exactly on the line of the screen.
                    var at = Math.Clamp(lineAt - (index * size) - (int)offsets[shown], 1, size - 3);
                    var key = new Canvas(size, size).Frame(1, Rgb.Gray);

                    Screen.ShowKey(position, isAcross ? key.FillRect(at, 0, 2, size, Rgb.White) : key.FillRect(0, at, size, 2, Rgb.White));
                },
                shown => string.Create(CultureInfo.InvariantCulture, $"PLACE:{(isAcross ? "X" : "Y")}:{index}:{offsets[shown]}:{offsets[1 - shown]}"),
                position
            );

            estimator.Answer(offsets[0], offsets[1], 1, answer);
        }

        return estimator;
    }

    // ---------------------------------------------------------------------------------------
    // The gaps between the keys. A device has no pixels in a gap, so nothing it shows can
    // tell how wide the gap is; the eye of the person can, because it sees whether a line
    // goes on straight behind a gap. The person is never asked for a number and never moves
    // anything: the same line is drawn for two widths of the gap, and the person takes the
    // drawing in which it is straighter. Many such small questions, each a little different,
    // narrow the width down (see GapEstimator).
    // ---------------------------------------------------------------------------------------

    private void MeasureGaps()
    {
        var grid = Screen.Grid;
        var size = Screen.Size;

        Begin("Gaps by eye", "How wide are the gaps between the keys? No device can say that, because it has no pixels there. But your eye sees whether a line goes on straight behind a gap. This works on every device, also on one without an image for the whole screen.");

        var chosen = Choose(
            "The gaps between the keys can be measured by eye, with lines that run from key to key: about 25 small questions for each direction.",
            [
                new Item(Label(size, "LINE\nTEST", Rgb.DarkGreen), "GAPS"),
                new Item(Label(size, "SKIP", Rgb.Gray), "SKIP"),
            ],
            NoneKey
        );

        if (chosen != 0 || grid.Count < 5)
        {
            Add("Gaps", chosen == 0 ? "not measured: the test needs at least five keys" : "not measured");
            return;
        }

        var random = Random;

        foreach (var isAcross in new[] { true, false })
        {
            var name = isAcross ? "Gap between columns" : "Gap between rows";

            if ((isAcross ? grid.CountX : grid.CountY) < 2)
            {
                continue;
            }

            var estimate = MeasureGap(isAcross, random);
            var (low, high) = estimate.Range();
            var known = isAcross ? Facts.KnownGapX : Facts.KnownGapY;
            var picks = $"from {estimate.Count} answers: {estimate.AgainstCount} against it, {estimate.SameCount} times no difference";

            // A range as wide as half a key says that the answers do not fit together.
            if (estimate.Count < 8 || high - low > size / 2)
            {
                Add(name, $"not measured: the answers do not say enough ({picks})");
                continue;
            }

            var result = string.Create(CultureInfo.InvariantCulture, $"{estimate.Mean:0} pixels, between {low:0.#} and {high:0.#} ({picks})");
            Add(name, result, Facts.KnownToLibraryAs.Length > 0 ? $"the library has {known}" : string.Empty);
        }
    }

    /// <summary>
    /// Asks until the gap in one direction is known as well as the person can see it.
    /// </summary>
    private GapEstimator MeasureGap(bool isAcross, Random random)
    {
        var grid = Screen.Grid;
        var size = Screen.Size;
        var estimator = new GapEstimator(size * 2);
        var drawn = new List<int>();

        Say(
            "The device shows one or a few lines that run from key to key. The same lines are drawn in two ways, 1 and 2.\n\n" +
            "OTHER:  shows the other drawing. Go back and forth as often as you like.\n" +
            "TAKE:   takes the drawing you see now, if its lines go on straighter behind the gaps.\n" +
            "SAME:   you see no difference.\n\n" +
            (isAcross ? "Now: the gaps between keys that are side by side." : "Now: the gaps between keys that are one above the other.")
        );

        Screen.Fill(Rgb.Black);

        while (!estimator.IsDone)
        {
            var (lower, higher) = estimator.NextPair(random);
            var drawing = GapDrawing.Create(grid, size, isAcross, higher, higher - lower, random);

            // Which of the two is shown first is left to chance.
            var widths = random.Next(2) == 0 ? new[] { lower, higher } : [higher, lower];

            foreach (var position in drawn.Except(drawing.Keys).Concat(drawing.Controls))
            {
                Screen.ShowKey(position, Canvas.Solid(size, Rgb.Black));
            }

            drawn = [.. drawing.Keys];

            var answer = AskWhichDrawing(
                drawing.Controls,
                shown =>
                {
                    for (var index = 0; index < drawing.Keys.Count; index++)
                    {
                        Screen.ShowKey(drawing.Keys[index], drawing.Draw(index, widths[shown]));
                    }
                },
                shown => string.Create(CultureInfo.InvariantCulture, $"GAP:{(isAcross ? "X" : "Y")}:{widths[shown]}:{widths[1 - shown]}:{drawing.JumpPerPixel}"),
                drawing.Keys[0]
            );

            estimator.Answer(widths[0], widths[1], drawing.JumpPerPixel, answer);
        }

        return estimator;
    }

    /// <summary>
    /// Shows one of two drawings and lets the person switch between them, until one is taken
    /// or the person says that there is no difference.
    /// </summary>
    /// <param name="controls">The positions of the keys for OTHER, TAKE and SAME.</param>
    /// <param name="draw">Draws the first (0) or the second (1) drawing.</param>
    /// <param name="name">The name of the question while a drawing is shown, for tests.</param>
    /// <param name="nameAt">The position the name is given for.</param>
    private GapAnswer AskWhichDrawing(IReadOnlyList<int> controls, Action<int> draw, Func<int, string> name, int nameAt)
    {
        var size = Screen.Size;
        var shown = 0;
        var hasSeenBoth = false;

        while (true)
        {
            draw(shown);

            var names = new Dictionary<string, int> { ["OTHER"] = controls[0] };
            Screen.ShowKey(controls[0], Label(size, "OTHER", Rgb.DarkBlue));

            // Nothing can be taken before both drawings were seen.
            if (hasSeenBoth)
            {
                Screen.ShowKey(controls[1], Label(size, $"TAKE\n{shown + 1}", Rgb.DarkGreen));
                Screen.ShowKey(controls[2], Label(size, "SAME", Rgb.Gray));

                names["TAKE"] = controls[1];
                names["SAME"] = controls[2];
                names[name(shown)] = nameAt;
            }

            reader.Forget();
            PageShown?.Invoke(names);

            var pressed = WaitForPosition();

            if (pressed == controls[0])
            {
                shown = 1 - shown;
                hasSeenBoth = true;
            }
            else if (hasSeenBoth && pressed == controls[1])
            {
                return shown == 0 ? GapAnswer.First : GapAnswer.Second;
            }
            else if (hasSeenBoth && pressed == controls[2])
            {
                return GapAnswer.Same;
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // Last: the library as an application uses it, if it knows the device.
    // ---------------------------------------------------------------------------------------

    private void CheckLibrary()
    {
        if (Facts.KnownToLibraryAs.Length == 0)
        {
            Add("Library", "does not know this device yet");
            return;
        }

        Begin("Library", "Until now the probe sent everything itself. This checks that the library draws on this device the right way with what it has for it, as an application would use it.");

        using var board = target.OpenWithLibrary();

        if (board is null)
        {
            Add("Library", "could not open the device");
            return;
        }

        var size = Math.Max(16, Facts.KnownKeySize);
        var count = Screen.Grid.Count;

        var items = Enumerable.Range(1, Math.Max(0, count - 3))
            .Select(n => new Item(new Canvas(size, size).Frame(2, Rgb.White).Text($"{n}", Rgb.White), null))
            .Append(new Item(Label(size, "ALL\nGOOD", Rgb.DarkGreen), "GOOD"))
            .Append(new Item(Label(size, "NOT\nGOOD", Rgb.Gray), "BAD"))
            .ToList();

        board.SetBrightness(100);

        var chosen = Choose(
            "Now the library draws, as an application would. Are the numbers the right way round, in the middle of their keys, and do they count row by row from the top left?",
            items,
            paint: (position, image) =>
            {
                if (position < board.Keys.Count)
                {
                    board.SetKeyBitmap(position, image.ToBitmap());
                }
            },
            size: size
        );

        var good = items.Count - 2;

        var result = chosen == good ? "draws the keys right" : "does NOT draw the keys right";

        Add($"Library ({Facts.KnownToLibraryAs})", chosen == None ? "can't tell" : result);
    }

    // ---------------------------------------------------------------------------------------
    // One question on the keys.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Shows keys to look at and keys to press, and waits for a press. The keys to choose from
    /// begin at the top left; the last keys are for "show it again" and for "none of them" or
    /// "can't tell". If there are more keys to show than the device has, a key shows the next ones.
    /// There is no time limit: an answer is only what a person pressed.
    /// </summary>
    /// <param name="say">The question in one or two sentences, for the computer.</param>
    /// <param name="items">The keys. A key without a name is only to look at.</param>
    /// <param name="noneLabel">The text of the key for "none of them" or "can't tell".</param>
    /// <param name="action">What the question is about, if it is something the device does. It can be done again with a key.</param>
    /// <param name="start">The key that has to be pressed before the action is done. Without it the action is done at once, which is only right if it changes nothing on the keys.</param>
    /// <param name="paint">How a key is drawn, if not by the probe itself.</param>
    /// <param name="size">The size of the images of the keys the probe adds, if not the one of the screen.</param>
    /// <returns>The index of the chosen item, or <see cref="None"/>.</returns>
    private int Choose(
        string say,
        IReadOnlyList<Item> items,
        string noneLabel = "?",
        Action? action = null,
        Start? start = null,
        Action<int, Canvas>? paint = null,
        int size = 0
    )
    {
        var count = Screen.Grid.Count;
        var perPage = count - 1 - (action is null ? 0 : 1);

        if (items.Count > perPage)
        {
            perPage--;
        }

        if (perPage < 1)
        {
            return None;
        }

        size = size == 0 ? Screen.Size : size;
        Say(say);

        var page = 0;
        var doAction = action is not null;
        var avoid = lastPressed;

        while (true)
        {
            var keys = new Dictionary<int, int>();
            var names = new Dictionary<string, int>();

            void Control(int position, int code, string name, Canvas image)
            {
                keys[position] = code;
                names[name] = position;
                Paint(position, image, null);
            }

            void Paint(int position, Canvas image, Orientation? orientation)
            {
                if (paint is null)
                {
                    Screen.ShowKey(position, image, orientation);
                }
                else
                {
                    paint(position, image);
                }
            }

            void Draw()
            {
                keys.Clear();
                names.Clear();

                // The key that was pressed last stays empty if there is room: a press that
                // comes late, or twice, must not be an answer to this question.
                var hasRoom = items.Count <= perPage && items.Count + (count - perPage) < count;
                var places = Enumerable.Range(0, count).Where(p => !hasRoom || p != avoid).ToList();
                var used = new HashSet<int>();

                for (var slot = 0; slot < perPage && (page * perPage) + slot < items.Count; slot++)
                {
                    var item = items[(page * perPage) + slot];
                    var position = places[slot];

                    used.Add(position);
                    Paint(position, item.Image, item.Orientation);

                    if (item.Name is { } name)
                    {
                        keys[position] = (page * perPage) + slot;
                        names[name] = position;
                    }
                }

                // Before letters are known to be readable, the keys can only say it with a color.
                var next = places.Count - 1;
                used.Add(places[next]);
                Control(places[next--], None, NoneKey, textWorks ? Label(size, noneLabel, Rgb.DarkRed) : Canvas.Solid(size, Rgb.Red));

                if (action is not null)
                {
                    used.Add(places[next]);
                    Control(places[next--], Again, AgainKey, Label(size, "AGAIN", Rgb.DarkBlue));
                }

                if (items.Count > perPage)
                {
                    used.Add(places[next]);
                    Control(places[next], More, MoreKey, textWorks ? Label(size, "MORE", Rgb.DarkBlue) : Canvas.Solid(size, Rgb.Blue));
                }

                foreach (var position in Enumerable.Range(0, count).Where(p => !used.Contains(p)))
                {
                    Paint(position, Canvas.Solid(size, Rgb.Black), null);
                }
            }

            if (doAction)
            {
                // Nothing on the device changes by itself: what a question is about only
                // happens when a key was pressed for it.
                if (start is not null)
                {
                    WaitForStart(start, size);
                }

                action!();
                doAction = false;

                if (start is { HidesKeys: true })
                {
                    Say("Look at the device.\n\nThen press any key on it to go on.");
                    Settle();
                    PageShown?.Invoke(new Dictionary<string, int> { [StartKey] = 0 });
                    WaitForPosition();
                }

                avoid = lastPressed;
                Say(say);
            }

            Draw();
            Settle();
            PageShown?.Invoke(names);

            int code;

            do
            {
                code = keys.GetValueOrDefault(WaitForPosition(), int.MinValue);
            }
            while (code == int.MinValue);

            switch (code)
            {
                case More:
                    page = (page + 1) % ((items.Count + perPage - 1) / perPage);
                    break;

                case Again:
                    doAction = true;
                    break;

                default:
                    return code;
            }
        }
    }

    /// <summary>
    /// A key of a question.
    /// </summary>
    /// <param name="Image">What the key shows.</param>
    /// <param name="Name">The name of the answer, or null if the key is only to look at.</param>
    /// <param name="Orientation">How the image is turned, if not the way that is believed to be right.</param>
    private sealed record Item(Canvas Image, string? Name, Orientation? Orientation = null);

    /// <summary>
    /// The key that starts what a question is about.
    /// </summary>
    /// <param name="Text">The text on the key.</param>
    /// <param name="Say">What the key does, for the computer.</param>
    /// <param name="HidesKeys">True if the keys can not show anything while it lasts, so any key ends it.</param>
    /// <param name="Prepare">What is done before the key is shown.</param>
    private sealed record Start(string Text, string Say, bool HidesKeys = false, Action? Prepare = null);

    /// <summary>
    /// A screen that is not a key, and how it takes an image.
    /// </summary>
    /// <param name="Command">The command that fills it.</param>
    /// <param name="Width">The width of its image, in pixels.</param>
    /// <param name="Height">The height of its image, in pixels.</param>
    /// <param name="Orientation">How an image has to be turned before it is sent.</param>
    private sealed record Window(WindowUpdateCommand Command, int Width, int Height, Orientation Orientation);
}
