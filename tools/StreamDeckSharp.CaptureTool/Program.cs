using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace StreamDeckSharp.CaptureTool;

/// <summary>
/// Shows what is in the recordings of the RecordingGuide example (folder <c>recordings</c>),
/// so nobody has to write a reader for USB captures to look at one.
/// </summary>
internal static class Program
{
    private const string Usage = """
        Shows what is in a recording of the RecordingGuide example (see recordings/README.md).

        Usage:
          summary <recording> [<recording> ...]
              The device, what was read from it, and how many reports of which kind and
              length were sent and received.

          dump <recording> [options]
              Everything in the order it happened: the lines of the log and the USB
              transfers, each with the seconds since the start of the run.

              --from <seconds>   Only from this time on.
              --to <seconds>     Only up to this time.
              --task <number>    Only what happened during this task of the log.
              --show <kinds>     Only these kinds, separated by commas:
                                 log, in, out, feature, control (default: all).
              --bytes <number>   How many bytes of each transfer are shown (default: 24).
              --collapse         One line for transfers that repeat with the same bytes.
              --write <file>     Also writes the bytes of the shown transfers to this file,
                                 one transfer after the other and nothing else. This is how
                                 a few reports are cut out of a recording for a test.

        A recording is a folder with capture.pcap and run.jsonl, or a pcap file alone
        (USBPcap of Windows, usbmon of Linux).
        """;

    private static readonly string[] AllKinds = ["log", "in", "out", "feature", "control"];

    private static int Main(string[] args)
    {
        try
        {
            switch (args.FirstOrDefault())
            {
                case "summary" when args.Length > 1:
                    foreach (var path in args[1..])
                    {
                        WriteSummary(Recording.Load(path));
                    }

                    return 0;

                case "dump" when args.Length > 1:
                    WriteDump(Recording.Load(args[1]), args[2..]);
                    return 0;

                default:
                    Console.WriteLine(Usage);
                    return args.Length == 0 ? 0 : 1;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static void WriteSummary(Recording recording)
    {
        Console.WriteLine(recording.Name);
        Console.WriteLine($"  Device:  {recording.ProductName ?? "?"} (vendor 0x{recording.VendorId:X4}, product 0x{recording.ProductId:X4}), serial number {recording.SerialNumber ?? "?"}");

        var seconds = recording.Transfers.Select(recording.SecondsOf).ToList();

        if (seconds.Count > 0)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  Capture: {recording.Transfers.Count} transfers, {seconds[0]:0.0} s to {seconds[^1]:0.0} s after the start of the run"));
        }

        WriteGroups("Feature reports read", recording.FeatureReportsRead, int.MaxValue);
        WriteGroups("Feature reports written", recording.FeatureReportsWritten, int.MaxValue);
        WriteGroups("Input reports, by their first bytes", recording.InputReports, 5);
        WriteGroups("Output reports, by their first bytes", recording.OutputReports, 2);

        var answers = recording.Log.Where(e => e.Kind == "answer").ToList();

        if (answers.Count > 0)
        {
            Console.WriteLine("  Answers of the person:");

            foreach (var answer in answers)
            {
                Console.WriteLine($"    task {answer.Task}: {answer.GetString("question")} -> {answer.GetString("answer")}");
            }
        }

        Console.WriteLine();
    }

    private static void WriteGroups(string title, IEnumerable<UsbTransfer> transfers, int prefixLength)
    {
        var groups = transfers
            .GroupBy(t => (t.Data.Length, Start: Convert.ToHexString(t.Data.Span[..Math.Min(prefixLength, t.Data.Length)])))
            .OrderBy(g => g.Key.Start, StringComparer.Ordinal)
            .ToList();

        if (groups.Count == 0)
        {
            return;
        }

        Console.WriteLine($"  {title}:");

        foreach (var group in groups)
        {
            var first = group.First().Data.Span;
            var shown = prefixLength == int.MaxValue ? $"{FormatBytes(first, 32)}  \"{FormatText(first)}\"" : FormatBytes(first, prefixLength);
            Console.WriteLine($"    {group.Count(),5} x {group.Key.Length,4} bytes  {shown}");
        }
    }

    private static void WriteDump(Recording recording, string[] options)
    {
        var from = double.NegativeInfinity;
        var to = double.PositiveInfinity;
        var kinds = AllKinds;
        var bytes = 24;
        var collapse = false;
        int? task = null;
        string writeTo = null;

        var remaining = new Queue<string>(options);

        while (remaining.TryDequeue(out var name))
        {
            if (name == "--collapse")
            {
                collapse = true;
                continue;
            }

            if (!remaining.TryDequeue(out var value))
            {
                throw new FormatException($"Unknown option or missing value: {name}");
            }

            switch (name)
            {
                case "--from":
                    from = double.Parse(value, CultureInfo.InvariantCulture);
                    break;

                case "--to":
                    to = double.Parse(value, CultureInfo.InvariantCulture);
                    break;

                case "--task":
                    task = int.Parse(value, CultureInfo.InvariantCulture);
                    break;

                case "--show":
                    kinds = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    break;

                case "--bytes":
                    bytes = int.Parse(value, CultureInfo.InvariantCulture);
                    break;

                case "--write":
                    writeTo = value;
                    break;

                default:
                    throw new FormatException($"Unknown option: {name}");
            }
        }

        if (kinds.Except(AllKinds).FirstOrDefault() is { } unknown)
        {
            throw new FormatException($"Unknown kind: {unknown}. Known are: {string.Join(", ", AllKinds)}");
        }

        if (task is not null)
        {
            // A task lasts from its first line in the log to the first line of what follows.
            var ofTask = recording.Log.Where(e => e.Task == task).ToList();

            if (ofTask.Count == 0)
            {
                throw new FormatException($"The log has no task {task}.");
            }

            var next = recording.Log.FirstOrDefault(e => e.Seconds > ofTask[^1].Seconds);
            from = Math.Max(from, ofTask[0].Seconds);
            to = Math.Min(to, next?.Seconds ?? double.PositiveInfinity);
        }

        var lines = recording.Log
            .Select(e => (e.Seconds, Kind: "log", Text: $"LOG      task {e.Task} {e.Kind} {FormatLogDetails(e)}", Transfer: (UsbTransfer)null))
            .Concat(recording.Transfers.Select(t => (Seconds: recording.SecondsOf(t), Kind: KindOf(t), Text: FormatTransfer(t, bytes), Transfer: t)))
            .Where(l => l.Seconds >= from && l.Seconds <= to && kinds.Contains(l.Kind))
            .OrderBy(l => l.Seconds)
            .ToList();

        var position = 0;

        while (position < lines.Count)
        {
            var (seconds, kind, text, _) = lines[position];
            var count = 1;

            while (collapse && kind != "log" && position + count < lines.Count && lines[position + count].Text == text)
            {
                count++;
            }

            var until = lines[position + count - 1].Seconds;
            var suffix = count > 1 ? string.Create(CultureInfo.InvariantCulture, $"  (x{count}, until {until:0.000})") : string.Empty;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{seconds,9:0.000}  {text}{suffix}"));

            position += count;
        }

        if (writeTo is not null)
        {
            var transfers = lines.Where(l => l.Transfer is not null).Select(l => l.Transfer).ToList();
            File.WriteAllBytes(writeTo, [.. transfers.SelectMany(t => t.Data.ToArray())]);
            Console.WriteLine($"Wrote {transfers.Count} transfers to {writeTo}");
        }
    }

    private static string KindOf(UsbTransfer transfer)
    {
        if (transfer.IsFeatureReportRead || transfer.IsFeatureReportWrite)
        {
            return "feature";
        }

        return transfer.Kind switch
        {
            UsbTransferKind.InterruptIn => "in",
            UsbTransferKind.InterruptOut => "out",
            UsbTransferKind.ControlIn or UsbTransferKind.ControlOut => "control",
            _ => throw new InvalidOperationException($"Unknown kind: {transfer.Kind}"),
        };
    }

    private static string FormatTransfer(UsbTransfer transfer, int bytes)
    {
        var data = transfer.Data.Span;

        var label = transfer.Kind switch
        {
            UsbTransferKind.InterruptIn => "IN      ",
            UsbTransferKind.InterruptOut => "OUT     ",
            _ when transfer.IsFeatureReportRead => "FEAT-GET",
            _ when transfer.IsFeatureReportWrite => "FEAT-SET",
            UsbTransferKind.ControlIn => $"CTRL-IN  {Convert.ToHexString(transfer.Setup.Span)} ->",
            UsbTransferKind.ControlOut => $"CTRL-OUT {Convert.ToHexString(transfer.Setup.Span)}",
            _ => throw new InvalidOperationException($"Unknown kind: {transfer.Kind}"),
        };

        return $"{label} dev {transfer.Device,-3} {data.Length,4} bytes  {FormatBytes(data, bytes)}";
    }

    private static string FormatLogDetails(RecordingLogEntry entry)
    {
        var details = entry.Json
            .EnumerateObject()
            .Where(p => p.Name is not ("utc" or "t" or "task" or "kind"))
            .Select(p => $"{p.Name}={p.Value.GetRawText()}");

        return string.Join(" ", details);
    }

    private static string FormatBytes(ReadOnlySpan<byte> data, int count)
    {
        var shown = data[..Math.Min(count, data.Length)];
        var text = new StringBuilder(Convert.ToHexString(shown));

        for (var i = text.Length - 2; i > 0; i -= 2)
        {
            text.Insert(i, ' ');
        }

        return shown.Length < data.Length ? $"{text} ..." : text.ToString();
    }

    private static string FormatText(ReadOnlySpan<byte> data)
    {
        var text = new StringBuilder();

        foreach (var value in data)
        {
            text.Append(value is >= 0x20 and < 0x7F ? (char)value : '.');
        }

        return text.ToString().TrimEnd('.');
    }
}
