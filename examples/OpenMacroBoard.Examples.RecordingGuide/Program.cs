using OpenMacroBoard.Examples.CommonStuff;
using OpenMacroBoard.SDK;
using StreamDeckSharp;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// <para>Leads through fixed tasks on a device while the USB traffic is recorded, so the
/// recording contains every kind of message of the device at a known time. There are two
/// kinds of runs: this library drives the device, or the Elgato software does and this
/// program only says what to do.</para>
/// <para>On Windows with USBPcap installed and on Linux (kernel module usbmon) the program
/// records by itself. The result is a folder with the capture, a log (what happened when,
/// what the user answered) and notes for whoever analyses it. After a recording the program
/// offers another one, each in a folder of its own.</para>
/// <para>Options: <c>--mode library|elgato</c>, <c>--tasks 3,5-7</c>, <c>--no-capture</c>,
/// <c>--console-answers</c>, <c>--virtual</c> (try the guide with any board, no capture),
/// <c>--usbmon-device /dev/usbmon2</c> (Linux: record one USB bus instead of all),
/// <c>--filter-capture output.pcap input.pcap ...</c> (reduce captures to Elgato devices).</para>
/// </summary>
internal static class Program
{
    private const string Notes = """
        # Notes for analysing this recording

        This folder was written by `OpenMacroBoard.Examples.RecordingGuide`.

        - `run.jsonl`: one JSON object per line. `utc` is the PC clock, the same clock the
          capture uses for its packet times. `task` is the fixed number of the task (0 = outside
          of tasks). `kind` says what the line is: `sent` (the library was asked to send this,
          and the call had returned), `event` (what the library reported), `instruction`,
          `answer`, `picked-key`, `result` (what a task concluded), `task-start`, `task-end`.
        - `task-retry`: the user asked to start the task again (for example because they did
          not look at the device in time). The `task-start` after it starts the task from its
          beginning, so what the task sent before is in the capture once more. Believe the
          last attempt: answers and results of the attempts before it are incomplete.
        - `capture.pcap`: the USB traffic, reduced to devices with Elgato's vendor ID 0x0FD9.
          The link type in the file header says which kind it is: 249 = USBPcap (recorded on
          Windows), 189 = Linux usbmon with headers of 48 bytes (recorded on Linux; a request
          "S" and its answer "C" are two packets there). `capture-started` in the log names
          the tool. If the user recorded by hand the file has another name and may contain
          other devices.
        - `capture-stopped` (Linux only) has `lostPackets`: more than 0 means the kernel
          dropped packets and the capture has gaps; -1 means the number could not be read.
        - `images/`: the image files that were used as icons in a run with the Elgato software.

        Read this before drawing conclusions:

        - Answers come from a person. A single answer that contradicts the bytes may be a slip
          of the finger. Questions about colors, key order and orientation were asked more than
          once with the candidates shuffled; compare the repetitions before believing either.
        - In a run with the library the answers were given by pressing keys on the device when
          `answer-check-result` says `onDevice: true`. The images of those answer keys and the
          key presses are in the capture too; `answer-keys-shown`, `answer-keys-cleared` and
          `answer` mark them, so they can be told apart from what a task tested.
        - "Key N" in the log is the key number of the library. Whether that is the key the
          user saw is exactly what tasks 3, 4 and 10 check.
        - A `connected False` event in the middle of a task means the cable or plug lost
          contact. Treat that task as unreliable.
        - In a run with the Elgato software this program did not talk to the device. Times of
          `instruction` and `instruction-done` frame what the user did in the software.
        - The capture started before the device was plugged in, so it contains the device's
          descriptors (vendor, product, serial number, HID report descriptor).
        - The serial number of the device is in the capture and in the log on purpose.
        """;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--filter-capture")
        {
            return FilterCapture(args);
        }

        // Ctrl+C must not leave the console in the soft color.
        Console.CancelKeyPress += (_, _) => Screen.Reset();
        Screen.Start();

        try
        {
            return Guide(args);
        }
        finally
        {
            Screen.Reset();
        }
    }

    private static int Guide(string[] args)
    {
        var isVirtual = args.Contains("--virtual");
        var modeOption = ReadOption(args, "--mode");
        var mode = modeOption ?? AskMode();

        // A recording together with --virtual is only for trying the recording itself.
        var usbmonDevice = ReadOption(args, "--usbmon-device");
        var wantsCapture = !args.Contains("--no-capture") && (!isVirtual || usbmonDevice is not null);
        var (startCapture, exitCode) = wantsCapture ? PrepareCapture(usbmonDevice) : (null, null);

        if (exitCode is not null)
        {
            return exitCode.Value;
        }

        // One start of the program can make several recordings, so the rights for recording
        // have to be given only once.
        while (true)
        {
            Record(args, mode, isVirtual, startCapture);

            Console.WriteLine();

            if (!isVirtual)
            {
                Console.WriteLine("You can unplug the Stream Deck now.");
            }

            Screen.WriteBright("Another recording? Y = yes (a new folder), N = quit: ");

            var wantsAnother = ReadYesNo();

            if (!wantsAnother)
            {
                return 0;
            }

            Screen.Clear();
            mode = modeOption ?? AskMode();
        }
    }

    /// <summary>
    /// Makes one recording: a folder of its own with log, notes, images and capture.
    /// </summary>
    private static void Record(string[] args, string mode, bool isVirtual, Func<string, RunLog, IUsbCapture> startCapture)
    {
        var isElgato = mode == "elgato";
        var folder = Path.GetFullPath(Path.Combine("recordings", $"{DateTime.Now:yyyyMMdd-HHmmss}-{mode}"));
        Directory.CreateDirectory(folder);

        var seed = Environment.TickCount;
        IUsbCapture capture = null;
        var deviceName = "unknown";

        using (var log = new RunLog(Path.Combine(folder, "run.jsonl")))
        {
            log.Write("start", ("mode", mode), ("seed", seed), ("os", Environment.OSVersion.ToString()), ("arguments", args));
            WriteNotes(folder);
            WriteImages(folder, log);

            IMacroBoard board = null;

            try
            {
                if (isVirtual)
                {
                    capture = startCapture?.Invoke(folder, log);
                    board = isElgato ? null : ExampleHelper.OpenPlainBoard(_ => true);
                    deviceName = "virtual";
                }
                else
                {
                    (capture, board, deviceName) = Connect(isElgato, startCapture, folder, log);
                }

                var guide = new Guide(log, board, seed);
                Describe(board, log);

                var tasks = SelectTasks(isElgato ? ElgatoTasks.Create() : LibraryTasks.Create(), board, ReadOption(args, "--tasks"), log);

                if (board is not null && !args.Contains("--console-answers"))
                {
                    guide.CheckAnswersOnDevice();
                }

                foreach (var task in tasks)
                {
                    RunTask(task, guide);
                }

                log.Task = 0;
                log.Write("closing");
            }
            finally
            {
                // Closing the board is part of the recording: the library shows the logo.
                board?.Dispose();
                capture?.Stop();
                FinishCapture(capture, folder, log);
                log.Write("end");
            }
        }

        Console.WriteLine();
        Console.WriteLine("Done. Everything is in this folder:");
        var finalFolder = RenameWithDevice(folder, deviceName);
        UsbmonCapture.GiveBackToUser(Path.GetDirectoryName(finalFolder), finalFolder);
        Console.WriteLine($"  {finalFolder}");

        if (capture is null && !isVirtual)
        {
            Screen.WriteLineBright("Stop your own USB capture now and put the file into that folder.");
        }
    }

    private static int FilterCapture(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("Usage: --filter-capture <output.pcap> <input.pcap> [<input.pcap> ...]");
            return 1;
        }

        var (read, kept) = UsbPcapFilter.Filter(args[2..], args[1]);
        Console.WriteLine($"{read} packets read, {kept} of Elgato devices written to {args[1]}.");

        return kept > 0 ? 0 : 2;
    }

    /// <summary>
    /// Finds out how the USB traffic can be recorded here. Recording needs more rights than
    /// a usual program has, so this may start the program again with those rights.
    /// </summary>
    /// <returns>
    /// How to start the recording (null: the program does not record), and the exit code if
    /// the program has to end now.
    /// </returns>
    private static (Func<string, RunLog, IUsbCapture> Start, int? ExitCode) PrepareCapture(string usbmonDevice)
    {
        if (OperatingSystem.IsLinux())
        {
            return PrepareLinuxCapture(usbmonDevice ?? UsbmonCapture.DefaultDevice);
        }

        var toolPath = UsbCapture.FindTool();

        if (toolPath.Length == 0)
        {
            return (null, null);
        }

        if (UsbCapture.IsElevated())
        {
            return ((folder, log) => UsbCapture.Start(toolPath, folder, log), null);
        }

        Console.WriteLine("Recording the USB traffic needs administrator rights.");
        Screen.WriteBright("Start again as administrator? Y = yes, N = go on without recording: ");

        var restart = ReadYesNo();

        if (restart && UsbCapture.TryRestartElevated())
        {
            return (null, 0);
        }

        if (restart)
        {
            Console.WriteLine("That did not work. Start this program from a terminal that runs as administrator.");
        }

        return (null, restart ? 1 : null);
    }

    private static (Func<string, RunLog, IUsbCapture> Start, int? ExitCode) PrepareLinuxCapture(string device)
    {
        var problem = UsbmonCapture.Prepare(device);

        if (problem.Length == 0)
        {
            return ((folder, log) => UsbmonCapture.Start(device, folder, log), null);
        }

        if (Environment.IsPrivilegedProcess)
        {
            Console.WriteLine($"This program can not record the USB traffic: {problem}");
            Console.WriteLine();
            return (null, null);
        }

        Console.WriteLine("Recording the USB traffic needs root rights (it reads the kernel's USB monitor).");
        Screen.WriteBright("Start again with sudo? Y = yes, N = go on without recording: ");

        var restart = ReadYesNo();
        var exitCode = restart ? UsbmonCapture.RunAgainWithSudo() ?? 1 : (int?)null;

        if (restart && exitCode == 1)
        {
            Console.WriteLine("If the program did not start: run it with sudo yourself.");
        }

        return (null, exitCode);
    }

    private static string ReadOption(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static string AskMode()
    {
        if (OperatingSystem.IsLinux())
        {
            // The Elgato software exists for Windows and macOS only.
            Console.WriteLine("This run: the library drives the device. (The Elgato software does not exist for");
            Console.WriteLine("Linux, so a run with it needs Windows.)");
            Console.WriteLine();
            return "library";
        }

        Screen.WriteLineBright("Who drives the device in this recording?");
        Console.WriteLine("  1 = this library (the usual run)");
        Console.WriteLine("  2 = the Elgato software (this program only tells you what to do)");
        Screen.WriteBright("Mode: ");

        while (true)
        {
            var key = Console.ReadKey(true).KeyChar;

            if (key is '1' or '2')
            {
                Console.WriteLine(key);
                return key == '1' ? "library" : "elgato";
            }
        }
    }

    private static bool ReadYesNo()
    {
        while (true)
        {
            var key = Console.ReadKey(true).Key;

            if (key is ConsoleKey.Y or ConsoleKey.N)
            {
                Console.WriteLine(key);
                return key == ConsoleKey.Y;
            }
        }
    }

    /// <summary>
    /// Starts the recording with no Stream Deck connected and then lets the user plug one in,
    /// so the recording also contains how the device introduces itself to the computer.
    /// </summary>
    /// <exception cref="InvalidOperationException">The library is to drive a device it does not know.</exception>
    private static (IUsbCapture Capture, IMacroBoard Board, string DeviceName) Connect(
        bool isElgato,
        Func<string, RunLog, IUsbCapture> startCapture,
        string folder,
        RunLog log
    )
    {
        if (isElgato)
        {
            Screen.WriteLineBright("Quit the Elgato software completely if it is running (icon next to the clock, Quit).");
        }

        WaitForDevices(0, "Unplug ALL Stream Decks.");

        IUsbCapture capture = null;

        if (startCapture is null)
        {
            Console.WriteLine("This program does not record by itself here. It can on Windows (with USBPcap from");
            Console.WriteLine("https://desowin.org/usbpcap/ and administrator rights) and on Linux (with root rights).");
            Screen.WriteBright("Start your own USB capture now, then press Enter: ");
            Console.ReadLine();
            log.Write("capture-manual");
        }
        else
        {
            capture = startCapture(folder, log);
            Console.WriteLine($"Recording USB traffic: {capture.Description}.");
        }

        var devices = WaitForDevices(1, "Plug in ONE Stream Deck.");
        log.Write("device-connected", ("devices", devices.Select(d => $"{d.DeviceName} | {d.DevicePath}").ToArray()));

        if (devices.Count != 1)
        {
            if (!isElgato)
            {
                capture?.Stop();
                throw new InvalidOperationException("This library does not know a connected device, so it can not drive it. Try a run with the Elgato software.");
            }

            Screen.WriteBright("This library does not know the device. Type its model name: ");
            var typed = (Console.ReadLine() ?? string.Empty).Trim();
            log.Write("device-typed", ("name", typed));
            return (capture, null, typed.Length == 0 ? "unknown" : typed);
        }

        Console.WriteLine($"Found: {devices[0].DeviceName}");
        Console.WriteLine();

        if (isElgato)
        {
            return (capture, null, devices[0].DeviceName);
        }

        // Without the write cache every image is on its way before the call returns, so the
        // times in the log fit the recording.
        var board = StreamDeck.OpenDevice(devices[0].DevicePath, new StreamDeckOptions { UseWriteCache = false });
        log.Write("device-opened", ("writeCache", false));

        return (capture, board, devices[0].DeviceName);
    }

    private static List<StreamDeckDeviceReference> WaitForDevices(int wanted, string instruction)
    {
        Screen.WriteBright(instruction);
        Console.WriteLine("  (waiting; Enter goes on anyway)");

        while (true)
        {
            List<StreamDeckDeviceReference> devices;

            try
            {
                devices = [.. StreamDeck.EnumerateDevices()];
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                devices = [];
            }

            if (devices.Count == wanted)
            {
                // A device that was just plugged in needs a moment.
                Thread.Sleep(wanted == 0 ? 500 : 2000);
                return devices;
            }

            if (Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Enter)
            {
                return devices;
            }

            Thread.Sleep(300);
        }
    }

    private static void Describe(IMacroBoard board, RunLog log)
    {
        if (board is null)
        {
            return;
        }

        log.Write(
            "board",
            ("keys", board.Keys.Count),
            ("keysX", board.Keys.CountX),
            ("keysY", board.Keys.CountY),
            ("displays", board.Displays.Select(d => $"{d.Id}: {d.Size.Width}x{d.Size.Height}").ToArray()),
            ("buttons", board.Buttons.Count),
            ("dials", board.Dials.Select(d => $"{d.Id}: stepsPerTurn={d.StepsPerTurn} button={d.Button?.Id.ToString(CultureInfo.InvariantCulture) ?? "none"}").ToArray()),
            ("touchSurfaces", board.TouchSurfaces.Select(s => $"{s.Id}: {s.Size.Width}x{s.Size.Height}").ToArray())
        );
    }

    private static List<GuideTask> SelectTasks(IReadOnlyList<GuideTask> all, IMacroBoard board, string preselected, RunLog log)
    {
        bool Applies(GuideTask task)
        {
            return task.Applies is null || board is null || task.Applies(board);
        }

        Console.WriteLine("Tasks:");

        foreach (var task in all)
        {
            Console.WriteLine($"  {task.Number,3}  {task.Title}{(Applies(task) ? string.Empty : "   (not on this device)")}");
        }

        while (true)
        {
            var text = preselected;
            preselected = null;

            if (text is null)
            {
                Screen.WriteBright("Which tasks? (Enter = all, or for example 3,5-7): ");
                text = Console.ReadLine() ?? string.Empty;
            }

            if (!TryParseSelection(text, out var numbers))
            {
                Console.WriteLine("Numbers and ranges separated by commas, please.");
                continue;
            }

            var selected = all.Where(task => (numbers.Count == 0 || numbers.Contains(task.Number)) && Applies(task)).ToList();

            log.Write("tasks-selected", ("typed", text), ("tasks", selected.Select(t => t.Number).ToArray()));
            Console.WriteLine();
            return selected;
        }
    }

    private static bool TryParseSelection(string text, out HashSet<int> numbers)
    {
        numbers = [];

        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-', StringSplitOptions.TrimEntries);

            if (ends.Length > 2
                || !int.TryParse(ends[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first)
                || !int.TryParse(ends[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var last)
                || last < first
                || last - first > 1000)
            {
                return false;
            }

            numbers.UnionWith(Enumerable.Range(first, last - first + 1));
        }

        return true;
    }

    private static void RunTask(GuideTask task, Guide guide)
    {
        guide.Log.Task = task.Number;

        while (!TryRunTask(task, guide))
        {
            // The user wants the task again, from its start.
            guide.Log.Write("task-retry");
        }

        guide.Pause();
    }

    /// <summary>
    /// Runs a task once, from its start.
    /// </summary>
    /// <returns>False if the user asked to start the task again.</returns>
    private static bool TryRunTask(GuideTask task, Guide guide)
    {
        guide.Log.Write("task-start", ("title", task.Title));
        guide.StartTask(task.Number, task.Title);
        guide.Pause();

        try
        {
            task.Run(guide);
            guide.Log.Write("task-end");
        }
        catch (RetryTaskException)
        {
            return false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The next task may still work, and the failure itself is worth knowing.
            guide.Log.Write("task-failed", ("exception", ex.ToString()));
            guide.Notice($"! Task {task.Number} failed ({ex.GetType().Name}: {ex.Message}). Going on with the next one.");
        }

        return true;
    }

    private static void FinishCapture(IUsbCapture capture, string folder, RunLog log)
    {
        if (capture is null)
        {
            return;
        }

        var output = Path.Combine(folder, "capture.pcap");
        var (read, kept) = UsbPcapFilter.Filter(capture.Files, output);
        log.Write("capture-filtered", ("packetsRead", read), ("packetsKept", kept));

        if (kept == 0)
        {
            Console.WriteLine("! No Elgato device was found in the recording. The raw files (raw-*.pcap) were kept.");
            Console.WriteLine("! They contain ALL USB devices, also keyboards. Do not share them unseen.");
            return;
        }

        // The raw files contain every USB device, also keyboards.
        foreach (var file in capture.Files.Where(File.Exists))
        {
            File.Delete(file);
        }

        Console.WriteLine($"Recording: {kept} of {read} packets belong to the Stream Deck and were kept.");
    }

    private static string RenameWithDevice(string folder, string deviceName)
    {
        // "Stream Deck +" becomes "stream-deck-plus".
        var letters = deviceName.ToLowerInvariant().Replace("+", "plus", StringComparison.Ordinal);
        var slug = new string([.. letters.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')]).Trim('-');

        try
        {
            var renamed = $"{folder}-{slug}";
            Directory.Move(folder, renamed);
            return renamed;
        }
        catch (IOException)
        {
            return folder;
        }
    }

    private static void WriteImages(string folder, RunLog log)
    {
        try
        {
            TestImages.WriteFiles(Path.Combine(folder, "images"));
        }
        catch (InvalidOperationException ex)
        {
            // No font on this system.
            log.Write("images-failed", ("exception", ex.Message));
        }
    }

    private static void WriteNotes(string folder)
    {
        File.WriteAllText(Path.Combine(folder, "ANALYSIS.md"), Notes);
    }
}
