using AwesomeAssertions;
using OpenMacroBoard.SDK;
using StreamDeckSharp.CaptureTool;
using StreamDeckSharp.Internals;
using StreamDeckSharp.Internals.HidComDriver;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace StreamDeckSharp.Tests;

/// <summary>
/// Tests against the recordings of real devices in the folder <c>recordings</c> of the
/// repository (see its README). Every recording is a run of the RecordingGuide example in
/// which this library drove a device while the USB traffic was captured, and a person
/// answered what the device showed.
/// </summary>
/// <remarks>
/// <para>
/// What the device sent is proof of how it talks: the tests give those bytes to the library
/// again. What the library sent is proof only together with the answers of the person (the
/// image was upright, the logo was shown, ...): the tests check that the library still sends
/// the bytes the device was seen to accept. A new recording in the folder is tested without
/// a change here.
/// </para>
/// </remarks>
public class RecordingTests
{
    private const byte OutputCommandKeyImage = 0x07;
    private const byte OutputCommandPartialWindowImage = 0x0C;

    /// <summary>
    /// Gets the names of the folders of all recordings.
    /// </summary>
    public static TheoryData<string> Recordings => [.. Recording.FindFolders(FindRecordingsFolder()).Select(Path.GetFileName)];

    /// <summary>
    /// Gets the names of the folders of the recordings of devices that take JPEG images.
    /// </summary>
    public static TheoryData<string> JpegRecordings =>
    [
        .. Recording
            .FindFolders(FindRecordingsFolder())
            .Where(folder => new Replay(Path.GetFileName(folder)).Hardware.Driver is HidComDriverStreamDeckJpeg)
            .Select(Path.GetFileName),
    ];

    [Fact]
    public void ThereAreRecordings()
    {
        // Without this, a folder that was moved would turn all tests here into nothing.
        Recordings.Should().NotBeEmpty();
        JpegRecordings.Should().NotBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Recordings))]
    public void TheDeviceOfTheRecordingIsKnown(string name)
    {
        var replay = new Replay(name);

        replay.Recording.VendorId.Should().Be(UsbConstants.VendorIds.ElgatoSystemsGmbH);
        replay.Hardware.Should().NotBeNull();

        // The log has what the run found: the same keys, displays, dials and so on.
        var found = replay.Recording.Log.Single(e => e.Kind == "board");
        var board = replay.Board;

        board.Keys.Count.Should().Be(found.GetInt32("keys"));
        board.Buttons.Should().HaveCount(found.GetInt32("buttons").Value);
        board.Displays.Should().HaveCount(found.Json.GetProperty("displays").GetArrayLength());
        board.Dials.Should().HaveCount(found.Json.GetProperty("dials").GetArrayLength());
        board.TouchSurfaces.Should().HaveCount(found.Json.GetProperty("touchSurfaces").GetArrayLength());
    }

    [Theory]
    [MemberData(nameof(Recordings))]
    public void InputReportsOfTheDeviceBecomeTheEventsOfTheLog(string name)
    {
        var replay = new Replay(name);

        var recording = replay.Recording;

        // The log also has when the device was unplugged and found again, which are no input
        // reports. What the device sent while the library did not have it open is not in the
        // log (in the recording on Linux the device was not found again, and keys were pressed).
        var connectionChanges = recording.Log
            .Where(e => e.Kind == "event" && e.GetString("text").StartsWith("connected ", StringComparison.Ordinal))
            .ToList();

        foreach (var report in recording.InputReports)
        {
            var lastChange = connectionChanges.LastOrDefault(e => e.Seconds < recording.SecondsOf(report));

            if (lastChange is null || lastChange.GetString("text") == "connected True")
            {
                replay.Hid.Send(report.Data.ToArray());
            }
        }

        var expected = recording.Events.Where(e => !e.StartsWith("connected ", StringComparison.Ordinal));

        replay.Events.Should().Equal(expected);
    }

    [Theory]
    [MemberData(nameof(Recordings))]
    public void ReportsHaveTheLengthsTheDriverExpects(string name)
    {
        var replay = new Replay(name);
        var recording = replay.Recording;
        var driver = replay.Hardware.Driver;

        recording.InputReports.Should().NotBeEmpty();
        recording.OutputReports.Should().NotBeEmpty();
        recording.FeatureReportsWritten.Should().NotBeEmpty();

        recording.InputReports.Select(r => r.Data.Length).Distinct().Should().Equal(driver.ExpectedInputReportLength);
        recording.OutputReports.Select(r => r.Data.Length).Distinct().Should().Equal(driver.ExpectedOutputReportLength);
        recording.FeatureReportsWritten.Select(r => r.Data.Length).Distinct().Should().Equal(driver.ExpectedFeatureReportLength);
    }

    [Theory]
    [MemberData(nameof(Recordings))]
    public void FeatureReportsOfTheDeviceGiveSerialNumberAndFirmwareVersion(string name)
    {
        var replay = new Replay(name);
        var recording = replay.Recording;

        foreach (var report in recording.FeatureReportsRead)
        {
            // One recording was made on Linux before the library read the whole report
            // there, so its reports are one byte short. The device fills up with zeros.
            var data = new byte[replay.Hardware.Driver.ExpectedFeatureReportLength];
            report.Data.Span.CopyTo(data);

            replay.Hid.FeatureReports[data[0]] = data;
        }

        var serialNumber = replay.Board.GetSerialNumber();
        var firmwareVersion = replay.Board.GetFirmwareVersion();

        // The serial number is also in the USB descriptors, which do not depend on how
        // the library reads the report. Old devices do not have it there.
        if (recording.SerialNumber is not null)
        {
            serialNumber.Should().Be(recording.SerialNumber);
        }

        // The run on Linux logged both with one wrong character in front (see above).
        serialNumber.Should().MatchRegex("^[A-Z0-9]{12}$");
        firmwareVersion.Should().MatchRegex(@"^[0-9]+(\.[0-9]+)+$");

        recording.Log.Single(e => e.GetString("serial") is not null).GetString("serial").Should().EndWith(serialNumber);
        recording.Log.Single(e => e.GetString("firmware") is not null).GetString("firmware").Should().EndWith(firmwareVersion);
    }

    [Theory]
    [MemberData(nameof(Recordings))]
    public void BrightnessAndLogoAreTheFeatureReportsTheDeviceAccepted(string name)
    {
        var replay = new Replay(name);
        var recording = replay.Recording;

        // The person saw the device get dark and bright again, and (on most devices) the logo.
        recording.Log.Single(e => e.GetString("name") == "brightness-changed").GetString("answer").Should().Be("yes");

        var percents = recording.Log
            .Where(e => e.Kind == "sent" && e.GetString("what") == "brightness")
            .Select(e => e.GetInt32("percent").Value)
            .ToList();

        percents.Should().Contain([10, 100]);

        foreach (var percent in percents)
        {
            replay.Board.SetBrightness((byte)percent);
        }

        replay.Board.ShowLogo();

        var featureLength = replay.Hardware.Driver.ExpectedFeatureReportLength;
        var sentNow = replay.Hid.Features.Select(f => Convert.ToHexString(Pad(f, featureLength))).Distinct();
        var recorded = recording.FeatureReportsWritten.Select(f => Convert.ToHexString(f.Data.Span)).Distinct();

        sentNow.Should().BeEquivalentTo(recorded);
    }

    [Theory]
    [MemberData(nameof(JpegRecordings))]
    public void ImagesAreSentInTheReportsTheDeviceAccepted(string name)
    {
        var replay = new Replay(name);
        var recorded = replay.Recording.OutputReports.Select(r => r.Data.ToArray()).ToList();

        // The reports are read here the way Elgato's documentation describes them, not with
        // the driver. Each image is then sent again: the encoder returns the recorded JPEG.
        var image = new MemoryStream();

        foreach (var report in recorded)
        {
            var (display, isLast, payload) = ReadImageReport(report, replay.Board.Keys.Count);
            image.Write(payload);

            if (!isLast)
            {
                continue;
            }

            replay.Encoder.Result = image.ToArray();
            image.SetLength(0);

            // A JPEG file from its first to its last marker.
            replay.Encoder.Result.Should().StartWith([0xFF, 0xD8]).And.EndWith([0xFF, 0xD9]);

            replay.Board.SetDisplayBitmap(display, KeyBitmap.Black);
        }

        image.Length.Should().Be(0, "the last image of the recording is complete");
        replay.Hid.Reports.Should().HaveCount(recorded.Count);

        for (var i = 0; i < recorded.Count; i++)
        {
            Convert.ToHexString(replay.Hid.Reports[i]).Should().Be(Convert.ToHexString(recorded[i]), $"report {i} is sent as in the recording");
        }
    }

    [Theory]
    [MemberData(nameof(JpegRecordings))]
    public void ImagesHaveTheSizeAndRotationThePersonSawAsCorrect(string name)
    {
        var replay = new Replay(name);
        var recording = replay.Recording;
        var driver = (HidComDriverStreamDeckJpeg)replay.Hardware.Driver;

        // The run drew a frame with a red square in its top left corner on the first key,
        // and the person said where the square was.
        recording.Log.Single(e => e.GetString("name") == "frame-red-corner").GetString("answer").Should().Be("top left");
        recording.Log.Single(e => e.GetString("name") == "frame-complete").GetString("answer").Should().Be("yes");

        var sent = recording.Log.First(e => e.Kind == "sent" && e.GetString("what") == "key frame image" && e.GetInt32("key") == 0);
        var before = recording.Log.Last(e => e.Seconds < sent.Seconds);

        // The image of key 0 that was sent between that line of the log and the one before it.
        var jpeg = recording.OutputReports
            .Where(r => recording.SecondsOf(r) > before.Seconds && recording.SecondsOf(r) <= sent.Seconds)
            .Select(r => ReadImageReport(r.Data.ToArray(), replay.Board.Keys.Count))
            .Where(r => r.Display == 0)
            .SelectMany(r => r.Payload)
            .ToArray();

        var onTheWire = KeyBitmap.Create.FromStream(new MemoryStream(jpeg));

        onTheWire.Width.Should().Be(driver.KeyImageSize);
        onTheWire.Height.Should().Be(driver.KeyImageSize);

        // Where the red square is in the image that went to the device says how the
        // device wants its images turned.
        var expectedCorner = driver.Rotation switch
        {
            ImageRotation.None => "top left",
            ImageRotation.Rotate180 => "bottom right",
            ImageRotation.Rotate90 or ImageRotation.Rotate270 => throw new InvalidOperationException("A recording of such a device is new: say here where the red square has to be."),
            _ => throw new InvalidOperationException($"No recording of a device with rotation {driver.Rotation} was expected."),
        };

        FindRedCorner(onTheWire).Should().Be(expectedCorner);
    }

    [Theory]
    [MemberData(nameof(Recordings))]
    public void DialsReportTheMeasuredStepsForAFullTurn(string name)
    {
        var replay = new Replay(name);

        var measured = replay.Recording.Log
            .Where(e => e.Kind == "result" && e.GetString("check") == "steps of one full turn")
            .Select(e => e.GetInt32("steps").Value)
            .ToList();

        // Only devices with dials have this measurement.
        measured.Count.Should().Be(replay.Board.Dials.Count > 0 ? 1 : 0);

        foreach (var steps in measured)
        {
            replay.Board.Dials.Should().OnlyContain(d => d.StepsPerTurn == steps);
        }
    }

    private static string FindRecordingsFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var candidate = Path.Combine(folder.FullName, "recordings");

            if (File.Exists(Path.Combine(folder.FullName, "StreamDeckSharp.sln")) && Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("The folder 'recordings' of the repository was not found above the test assembly.");
    }

    private static byte[] Pad(byte[] data, int length)
    {
        var padded = new byte[Math.Max(length, data.Length)];
        data.CopyTo(padded, 0);
        return padded;
    }

    /// <summary>
    /// Reads an output report with a part of an image: "Update Key Image" (0x07) or
    /// "Update Partial Window Image" (0x0C) of Elgato's HID documentation.
    /// </summary>
    /// <exception cref="InvalidDataException">The report is no part of an image.</exception>
    private static (int Display, bool IsLast, byte[] Payload) ReadImageReport(byte[] report, int keyCount)
    {
        report[0].Should().Be(0x02);

        switch (report[1])
        {
            case OutputCommandKeyImage:
                var keyLength = BinaryPrimitives.ReadUInt16LittleEndian(report.AsSpan(4));
                return (report[2], report[3] != 0, report.AsSpan(8, keyLength).ToArray());

            case OutputCommandPartialWindowImage:
                var windowLength = BinaryPrimitives.ReadUInt16LittleEndian(report.AsSpan(13));
                return (keyCount, report[10] != 0, report.AsSpan(16, windowLength).ToArray());

            default:
                throw new InvalidDataException($"Unexpected output command 0x{report[1]:X2}.");
        }
    }

    /// <summary>
    /// Returns the corner of the image whose quarter is the most red.
    /// </summary>
    private static string FindRedCorner(KeyBitmap bitmap)
    {
        var pixels = ((IKeyBitmapDataAccess)bitmap).GetData().Span;
        var redness = new Dictionary<string, long>();

        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = pixels.Slice(((y * bitmap.Width) + x) * 3, 3);
                var corner = $"{(y < bitmap.Height / 2 ? "top" : "bottom")} {(x < bitmap.Width / 2 ? "left" : "right")}";

                // Red without green and blue: white counts nothing.
                redness[corner] = redness.GetValueOrDefault(corner) + Math.Max(0, pixel[2] - Math.Max(pixel[0], pixel[1]));
            }
        }

        return redness.MaxBy(r => r.Value).Key;
    }

    /// <summary>
    /// A recording and a board of the library for its device that is connected to nothing.
    /// </summary>
    private sealed class Replay
    {
        public Replay(string name)
        {
            Recording = Recording.Load(Path.Combine(FindRecordingsFolder(), name));
            Hardware = StreamDeckSharp.Hardware.GetInternalHardwareInfos(new UsbVendorProductPair(Recording.VendorId, Recording.ProductId));

            if (Hardware is null)
            {
                return;
            }

            Hid = new ReplayHid(Hardware.Driver.ExpectedOutputReportLength);
            Board = new BasicHidClient(Hid, Hardware.Layout, Hardware.Driver, Encoder);

            // The texts of the RecordingGuide example for the events of a board.
            Board.KeyStateChanged += (_, e) => Events.Add($"key {e.Key} {(e.IsDown ? "down" : "up")}");
            Board.ButtonStateChanged += (_, e) => Events.Add($"button {e.Button} {(e.IsDown ? "down" : "up")}");
            Board.DialRotated += (_, e) => Events.Add($"dial {e.Dial} steps {e.Steps}");

            Board.Touched += (_, e) => Events.Add(
                $"touch {e.TouchSurface} {e.Gesture} {e.Position.X},{e.Position.Y} -> {e.EndPosition.X},{e.EndPosition.Y}"
            );
        }

        public Recording Recording { get; }
        public UsbHardwareIdAndDriver Hardware { get; }
        public ReplayHid Hid { get; }
        public BasicHidClient Board { get; }
        public FixedJpegEncoder Encoder { get; } = new();
        public List<string> Events { get; } = [];
    }

    private sealed class FixedJpegEncoder : IJpegEncoder
    {
        public byte[] Result { get; set; } = [];

        public byte[] Encode(ReadOnlySpan<byte> bitmapDataBgr24, int width, int height)
        {
            return Result;
        }
    }

    private sealed class ReplayHid : IStreamDeckHid
    {
        public ReplayHid(int outputReportLength)
        {
            OutputReportLength = outputReportLength;
        }

        public event EventHandler<ReportReceivedEventArgs> ReportReceived;

        public event EventHandler<ConnectionEventArgs> ConnectionStateChanged
        {
            add => _ = value;
            remove => _ = value;
        }

        public Dictionary<byte, byte[]> FeatureReports { get; } = [];
        public List<byte[]> Reports { get; } = [];
        public List<byte[]> Features { get; } = [];
        public bool IsConnected => true;
        public int OutputReportLength { get; }

        public void Send(byte[] report)
        {
            ReportReceived?.Invoke(this, new ReportReceivedEventArgs(report));
        }

        public bool WriteFeature(byte[] featureData)
        {
            Features.Add([.. featureData]);
            return true;
        }

        public bool WriteReport(byte[] reportData)
        {
            // The board reuses its buffer, so each report is copied.
            Reports.Add([.. reportData]);
            return true;
        }

        public bool ReadFeatureData(byte id, out byte[] data)
        {
            return FeatureReports.TryGetValue(id, out data);
        }

        public void Dispose()
        {
            // Nothing to release.
        }
    }
}
