using HidSharp;
using HidSharp.Reports;
using OpenMacroBoard.SDK;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// A real device. Input reports and feature reports are read from it directly; images go
/// through the library, which is told to treat the device the way a hypothesis says.
/// </summary>
internal sealed class HidProbeTarget : IProbeTarget
{
    private const byte MainUnitInformationReportId = 0x08;

    private readonly HidDevice device;
    private readonly HidStream stream;
    private readonly BlockingCollection<byte[]> input = [];
    private byte[] featureReportIds = [];

    public HidProbeTarget(HidDevice device)
    {
        this.device = device;

        if (!device.TryOpen(out stream))
        {
            throw new IOException("The device could not be opened. Close the Elgato software and other programs that use it, then try again.");
        }

        // Reports are read without a time limit, as the library does it: a read that is given
        // up after a short time can lose the report that comes just then.
        stream.ReadTimeout = Timeout.Infinite;
        new Thread(ReadReports) { IsBackground = true, Name = "Probe input" }.Start();
    }

    public string LastError { get; private set; } = string.Empty;

    public void Dispose()
    {
        stream.Dispose();
    }

    public DeviceFacts ReadFacts(bool includeSerialNumber)
    {
        var facts = new DeviceFacts
        {
            VendorId = device.VendorID,
            ProductId = device.ProductID,
            ProductName = Try(device.GetProductName),
            Manufacturer = Try(device.GetManufacturer),
            UsbSerialNumber = includeSerialNumber ? Try(device.GetSerialNumber) : "(left out)",
            DeviceRelease = Try(device.ReleaseNumber.ToString),
            InputReportLength = device.GetMaxInputReportLength(),
            OutputReportLength = device.GetMaxOutputReportLength(),
            FeatureReportLength = device.GetMaxFeatureReportLength(),
        };

        ReadKnownToLibrary(facts);

        ReportDescriptor descriptor;

        try
        {
            facts.ReportDescriptor = Convert.ToHexString(device.GetRawReportDescriptor());
            descriptor = device.GetReportDescriptor();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or NotImplementedException)
        {
            facts.ReportDescriptor = $"(not available: {ex.Message})";
            return facts;
        }

        facts.Reports.AddRange(descriptor.Reports.Select(r => $"{r.ReportType} report 0x{r.ReportID:X2}, {r.Length} bytes"));
        featureReportIds = [.. descriptor.FeatureReports.Select(r => r.ReportID)];

        return facts;
    }

    public void ReadFeatureReports(DeviceFacts facts, bool includeSerialNumber, bool onlyUnitInformation)
    {
        var serialNumber = Try(device.GetSerialNumber);

        var wanted = featureReportIds
            .Where(id => (!onlyUnitInformation || id == MainUnitInformationReportId) && !facts.FeatureReports.Exists(r => r.ReportId == $"0x{id:X2}"));

        foreach (var reportId in wanted)
        {
            var reading = ReadFeature(reportId);

            // The serial number is in one of the feature reports, as text.
            if (!includeSerialNumber && serialNumber.Length > 0 && reading.Text.Contains(serialNumber, StringComparison.Ordinal))
            {
                reading = new FeatureReading(reading.ReportId, "(left out: it has the serial number)", string.Empty, string.Empty);
            }
            else if (reportId == MainUnitInformationReportId && reading.Error.Length == 0)
            {
                facts.UnitInformation = ReadUnitInformation(Convert.FromHexString(reading.Bytes));
            }

            facts.FeatureReports.Add(reading);
        }
    }

    public bool TryReadInput(TimeSpan timeout, out byte[] report)
    {
        if (input.TryTake(out var taken, timeout))
        {
            report = taken;
            return true;
        }

        report = [];
        return false;
    }

    public bool Write(byte[] report)
    {
        return Send(() => stream.Write(report));
    }

    public bool WriteFeature(byte[] report)
    {
        var data = new byte[device.GetMaxFeatureReportLength()];
        Array.Copy(report, data, Math.Min(report.Length, data.Length));

        return Send(() => stream.SetFeature(data));
    }

    public IMacroBoard? OpenWithLibrary()
    {
        var known = StreamDeck.EnumerateDevices().FirstOrDefault(d => d.DevicePath == device.DevicePath);
        return known?.Open(false);
    }

    private static string Try(Func<string> read)
    {
        try
        {
            return read() ?? string.Empty;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    private static UnitInformation? ReadUnitInformation(byte[] report)
    {
        if (report.Length < 11)
        {
            return null;
        }

        int Read16(int offset)
        {
            return report[offset] | (report[offset + 1] << 8);
        }

        var hasWindow = report.Length >= 21;
        var unit = new UnitInformation(report[1], report[2], Read16(3), Read16(5), Read16(7), Read16(9), hasWindow ? Read16(17) : 0, hasWindow ? Read16(19) : 0);

        // Older devices have a report with this ID that says nothing: only zeros.
        return unit is { Rows: > 0, Columns: > 0, KeyWidth: > 0 } ? unit : null;
    }

    private void ReadKnownToLibrary(DeviceFacts facts)
    {
        var known = StreamDeck.EnumerateDevices().FirstOrDefault(d => d.DevicePath == device.DevicePath);

        if (known is null)
        {
            return;
        }

        facts.KnownToLibraryAs = known.DeviceName;
        facts.KnownCountX = known.Keys.CountX;
        facts.KnownCountY = known.Keys.CountY;
        facts.KnownKeySize = known.Keys.KeySize;
        facts.KnownGapX = known.Keys.GapSizeX;
        facts.KnownGapY = known.Keys.GapSizeY;
    }

    private void ReadReports()
    {
        try
        {
            while (true)
            {
                input.Add(stream.Read());
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or TimeoutException or InvalidOperationException)
        {
            // The device was closed or unplugged: no more reports.
        }
    }

    private bool Send(Action send)
    {
        try
        {
            send();
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or NotSupportedException or ObjectDisposedException)
        {
            LastError = ex.Message;
            return false;
        }
    }

    private FeatureReading ReadFeature(byte reportId)
    {
        var id = $"0x{reportId:X2}";

        // Linux puts the report ID in front once more, so one byte more is asked for there.
        var buffer = new byte[device.GetMaxFeatureReportLength() + (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? 1 : 0)];
        buffer[0] = reportId;

        try
        {
            stream.GetFeature(buffer);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or NotSupportedException)
        {
            return new FeatureReading(id, string.Empty, string.Empty, ex.Message);
        }

        var text = new StringBuilder();

        foreach (var value in buffer)
        {
            text.Append(value is >= 0x20 and < 0x7F ? (char)value : '.');
        }

        return new FeatureReading(id, Convert.ToHexString(buffer), text.ToString().Trim('.'), string.Empty);
    }
}
