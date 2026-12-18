using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace StreamDeckSharp.CaptureTool;

/// <summary>
/// One folder of the RecordingGuide example: the USB capture (<c>capture.pcap</c>) and the
/// log of what happened when (<c>run.jsonl</c>).
/// </summary>
public sealed class Recording
{
    private const string CaptureFileName = "capture.pcap";
    private const string LogFileName = "run.jsonl";

    private const int DescriptorTypeDevice = 1;
    private const int DescriptorTypeString = 3;
    private const int DeviceDescriptorSize = 18;

    private Recording(string name, IReadOnlyList<UsbTransfer> transfers, IReadOnlyList<RecordingLogEntry> log)
    {
        Name = name;
        Transfers = transfers;
        Log = log;

        // The log counts its seconds from the start of the run. Without a log the first packet is the start.
        Start = log.Count > 0
            ? log[0].Utc.AddSeconds(-log[0].Seconds)
            : transfers.Select(t => t.Time).FirstOrDefault();
    }

    /// <summary>
    /// Gets the name of the folder (or of the capture file, if there is no folder of a recording).
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the time the seconds of the log are counted from.
    /// </summary>
    public DateTimeOffset Start { get; }

    /// <summary>
    /// Gets everything of the capture, in its order.
    /// </summary>
    public IReadOnlyList<UsbTransfer> Transfers { get; }

    /// <summary>
    /// Gets the lines of the log. Empty if there is no log.
    /// </summary>
    public IReadOnlyList<RecordingLogEntry> Log { get; }

    /// <summary>
    /// Gets the input reports the device sent (keys, dials, touches), each with its report ID in front.
    /// </summary>
    public IEnumerable<UsbTransfer> InputReports => Transfers.Where(t => t.Kind == UsbTransferKind.InterruptIn);

    /// <summary>
    /// Gets the output reports that were sent to the device (images), each with its report ID in front.
    /// </summary>
    public IEnumerable<UsbTransfer> OutputReports => Transfers.Where(t => t.Kind == UsbTransferKind.InterruptOut);

    /// <summary>
    /// Gets the feature reports that were read from the device (firmware version, serial number).
    /// </summary>
    public IEnumerable<UsbTransfer> FeatureReportsRead => Transfers.Where(t => t.IsFeatureReportRead);

    /// <summary>
    /// Gets the feature reports that were sent to the device (brightness, logo).
    /// </summary>
    public IEnumerable<UsbTransfer> FeatureReportsWritten => Transfers.Where(t => t.IsFeatureReportWrite);

    /// <summary>
    /// Gets what the library reported during the run (the lines of the kind <c>event</c>),
    /// for example <c>key 3 down</c> or <c>dial 0 steps 1</c>.
    /// </summary>
    public IEnumerable<string> Events => Log.Where(e => e.Kind == "event").Select(e => e.GetString("text"));

    /// <summary>
    /// Gets the USB vendor ID from the device descriptor in the capture, or 0 if the capture has none.
    /// </summary>
    public int VendorId => ReadDeviceDescriptorUInt16(8);

    /// <summary>
    /// Gets the USB product ID from the device descriptor in the capture, or 0 if the capture has none.
    /// </summary>
    public int ProductId => ReadDeviceDescriptorUInt16(10);

    /// <summary>
    /// Gets the name of the product from the descriptors in the capture, or null if the capture does not have it.
    /// </summary>
    public string ProductName => ReadStringDescriptor(15);

    /// <summary>
    /// Gets the serial number from the descriptors in the capture, or null if the capture does not have it.
    /// This is what the operating system shows, read without the reports of the HID protocol.
    /// </summary>
    public string SerialNumber => ReadStringDescriptor(16);

    /// <summary>
    /// Loads a recording.
    /// </summary>
    /// <param name="path">The folder of a recording, or a capture file without a log.</param>
    public static Recording Load(string path)
    {
        if (File.Exists(path))
        {
            return new Recording(Path.GetFileName(path), UsbCaptureFile.Read(path), []);
        }

        var logFile = Path.Combine(path, LogFileName);

        var log = File.Exists(logFile)
            ? File.ReadLines(logFile)
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line => new RecordingLogEntry(JsonDocument.Parse(line).RootElement))
                .ToList()
            : [];

        return new Recording(
            Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))),
            UsbCaptureFile.Read(Path.Combine(path, CaptureFileName)),
            log
        );
    }

    /// <summary>
    /// Returns the folders of all recordings in a folder, ordered by name.
    /// </summary>
    /// <param name="recordingsFolder">The folder <c>recordings</c> of the repository.</param>
    public static IReadOnlyList<string> FindFolders(string recordingsFolder)
    {
        return Directory
            .GetDirectories(recordingsFolder)
            .Where(folder => File.Exists(Path.Combine(folder, CaptureFileName)))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Returns the seconds between the start of the run and a transfer, as the log counts them.
    /// </summary>
    public double SecondsOf(UsbTransfer transfer)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        return (transfer.Time - Start).TotalSeconds;
    }

    private UsbTransfer FindDeviceDescriptor()
    {
        return Transfers.FirstOrDefault(
            t => t.IsDescriptor && t.DescriptorType == DescriptorTypeDevice && t.Data.Length >= DeviceDescriptorSize
        );
    }

    private int ReadDeviceDescriptorUInt16(int offset)
    {
        var descriptor = FindDeviceDescriptor();

        if (descriptor is null)
        {
            return 0;
        }

        var data = descriptor.Data.Span;
        return data[offset] | (data[offset + 1] << 8);
    }

#pragma warning disable AV1135 // Do not return null for strings: null says that the capture does not have the text
    private string ReadStringDescriptor(int indexOffsetInDeviceDescriptor)
    {
        var descriptor = FindDeviceDescriptor();

        if (descriptor is null)
        {
            return null;
        }

        var index = descriptor.Data.Span[indexOffsetInDeviceDescriptor];

        // Index 0 is the list of languages, not a text.
        var text = Transfers.FirstOrDefault(
            t => index != 0 && t.IsDescriptor && t.DescriptorType == DescriptorTypeString && t.DescriptorIndex == index && t.Data.Length >= 2
        );

        if (text is null)
        {
            return null;
        }

        // A string descriptor: its length, its type, then UTF-16.
        var data = text.Data.Span;
        var length = Math.Min(data[0], data.Length);

        return Encoding.Unicode.GetString(data[2..length]);
    }
#pragma warning restore AV1135
}
