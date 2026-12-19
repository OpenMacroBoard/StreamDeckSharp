using System;
using System.Collections.Generic;
using System.Linq;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// Reads the input reports of the device as bytes and finds the key presses in them. The probe
/// does this itself and not with the library, because it has to work before anybody knows how
/// many keys the device has, and because it wants to keep every report, also unknown ones.
/// </summary>
internal sealed class InputReader
{
    private const int MaxOtherReports = 2000;

    private readonly IProbeTarget target;
    private readonly Queue<int> pressed = new();
    private byte[] lastStates = [];

    public InputReader(IProbeTarget target)
    {
        this.target = target;
    }

    /// <summary>
    /// Gets or sets where the keys are in a report. Without it no key press is found.
    /// </summary>
    public InputFormat? Format { get; set; }

    /// <summary>
    /// Gets the reports that were no key reports, in the order they came, as hexadecimal text
    /// of their first bytes.
    /// </summary>
    public List<string> OtherReports { get; } = [];

    /// <summary>
    /// Works out where the keys are, from reports of keys that were pressed and released.
    /// </summary>
    /// <returns>Null if no report has a pressed key.</returns>
    public static InputFormat? FindFormat(IReadOnlyList<byte[]> reports)
    {
        // The main protocol: 01, then what the report is (0 = keys), then how many bytes follow.
        // Released keys tell it apart from the older reports, which are all zero then.
        var withKeyCommand = reports.Where(r => r.Length >= 8 && r[0] == 0x01 && r[1] == 0x00).ToList();
        var lengths = withKeyCommand.Select(r => r[2] | (r[3] << 8)).Distinct().ToList();

        var isMain = withKeyCommand.Count > 0
            && lengths.Count == 1
            && lengths[0] > 0
            && withKeyCommand.TrueForAll(r => lengths[0] + 4 <= r.Length);

        if (isMain)
        {
            var format = new InputFormat(4, lengths[0], true);
            return withKeyCommand.Exists(r => FirstPressed(format, r) is not null) ? format : null;
        }

        // The older reports: the report ID, then one byte for each key.
        var positions = new List<int>();

        foreach (var report in reports)
        {
            for (var index = 1; index < report.Length; index++)
            {
                // Only bytes that are 0 or 1 in every report can be keys.
                if (report[index] == 1 && !positions.Contains(index) && reports.All(r => r.Length > index && r[index] <= 1))
                {
                    positions.Add(index);
                }
            }
        }

        return positions.Count == 0 ? null : new InputFormat(positions.Min(), positions.Max() - positions.Min() + 1, false);
    }

    /// <summary>
    /// Returns the device index of the first key that is pressed in a report.
    /// </summary>
    public static int? FirstPressed(InputFormat format, byte[] report)
    {
        if (!IsKeyReport(format, report))
        {
            return null;
        }

        for (var key = 0; key < format.Count; key++)
        {
            if (report[format.Offset + key] != 0)
            {
                return key;
            }
        }

        return null;
    }

    /// <summary>
    /// Waits for a report and returns its bytes, whatever it is.
    /// </summary>
    public bool TryReadRaw(TimeSpan timeout, out byte[] report)
    {
        return target.TryReadInput(timeout, out report);
    }

    /// <summary>
    /// Waits for a key to be pressed.
    /// </summary>
    /// <returns>The device index of the key, or null if no key was pressed in that time.</returns>
    public int? WaitForKeyDown(TimeSpan timeout)
    {
        if (pressed.Count == 0 && target.TryReadInput(timeout, out var report))
        {
            Read(report);
        }

        return pressed.Count > 0 ? pressed.Dequeue() : null;
    }

    /// <summary>
    /// Throws away what was pressed before a question was on the device.
    /// </summary>
    public void Forget()
    {
        while (target.TryReadInput(TimeSpan.FromMilliseconds(20), out var report))
        {
            Read(report);
        }

        pressed.Clear();
    }

    private static bool IsKeyReport(InputFormat format, byte[] report)
    {
        return report.Length >= format.Offset + format.Count && (!format.HasCommandByte || report[1] == 0x00);
    }

    private void Read(byte[] report)
    {
        var format = Format;

        if (format is null || !IsKeyReport(format, report))
        {
            if (OtherReports.Count < MaxOtherReports)
            {
                OtherReports.Add(Convert.ToHexString(report.AsSpan(0, Math.Min(24, report.Length))));
            }

            return;
        }

        var states = report.AsSpan(format.Offset, format.Count).ToArray();

        for (var key = 0; key < states.Length; key++)
        {
            var wasDown = key < lastStates.Length && lastStates[key] != 0;

            if (states[key] != 0 && !wasDown)
            {
                pressed.Enqueue(key);
            }
        }

        lastStates = states;
    }
}
