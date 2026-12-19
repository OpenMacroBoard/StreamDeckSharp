using AwesomeAssertions;
using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace StreamDeckSharp.Tests;

/// <summary>
/// Tests with bytes that real devices sent or accepted. The bytes were copied by hand from
/// the recordings in the folder <c>recordings</c> of the repository; each test names the
/// recording and the seconds in it where they are found.
/// </summary>
/// <remarks>
/// <para>
/// These tests do not read the recordings and know nothing about the RecordingGuide example
/// that made them, so that example and the format of its log can change freely. The
/// recordings are the archive to look things up in (see <c>recordings/README.md</c>); what
/// was learned from one is written down here as a test of its own.
/// </para>
/// <para>
/// The files in the folder <c>RecordedReports</c> are output reports cut out of a recording
/// (<c>dump --write</c> of the CaptureTool), one report after the other: images that a
/// person saw on the device and answered questions about.
/// </para>
/// </remarks>
public class RecordedDeviceTests
{
    // The seconds in the tests of the Stream Deck + are those of the recording
    // 20261218-165026-library-stream-deck-plus.

    private const byte OutputCommandKeyImage = 0x07;
    private const byte OutputCommandPartialWindowImage = 0x0C;

    /// <summary>
    /// Gets the recorded images: the device, the file with the reports, the display the
    /// image was sent to, its size, and the corner of the red square in the JPEG.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every image is a white frame with a red square in its top left corner. The person
    /// answered that the frame was complete and the red square at the top left.
    /// </para>
    /// </remarks>
    public static TheoryData<string, string, int, int, int, string> RecordedImages { get; } = new()
    {
        // 20261218-162527-library-stream-deck-mk-2 at 144.924 s. The MK.2 wants its images
        // turned by 180 degrees, so in the JPEG the square is at the bottom right.
        { "MK2", "StreamDeckMK2.KeyFrame.bin", 0, 72, 72, "bottom right" },

        // 20261218-165026-library-stream-deck-plus at 66.844 s.
        { "Plus", "StreamDeckPlus.KeyFrame.bin", 0, 120, 120, "top left" },

        // 20261218-165026-library-stream-deck-plus at 87.701 s: the touch strip.
        { "Plus", "StreamDeckPlus.WindowFrame.bin", 8, 800, 100, "top left" },
    };

    [Theory]
    [MemberData(nameof(RecordedImages))]
    public void ImagesAreSentInTheReportsTheDeviceAccepted(string device, string file, int display, int width, int height, string redCorner)
    {
        var context = new RecordedContext(GetHardware(device));
        var recorded = ReadReports(file, context.Hardware.Driver.ExpectedOutputReportLength);

        // The reports are read here the way Elgato's documentation describes them, not with
        // the driver of the library.
        var parts = recorded.ConvertAll(ReadImageReport);

        // Only the last report says that the image is complete.
        parts.SkipLast(1).Should().OnlyContain(p => !p.IsLast);
        parts[^1].IsLast.Should().BeTrue();
        parts.Should().OnlyContain(p => p.IsWindow == (display >= context.Board.Keys.Count));
        parts.Where(p => !p.IsWindow).Should().OnlyContain(p => p.Key == display);

        var jpeg = parts.SelectMany(p => p.Payload).ToArray();

        // A JPEG file from its first to its last marker, of the size of the display.
        jpeg.Should().StartWith([0xFF, 0xD8]).And.EndWith([0xFF, 0xD9]);

        var onTheWire = KeyBitmap.Create.FromStream(new MemoryStream(jpeg));

        onTheWire.Width.Should().Be(width);
        onTheWire.Height.Should().Be(height);
        context.Board.Displays[display].Size.Should().Be(new OmbSize(width, height));

        // Where the red square is in the image that went to the device says how the device
        // wants its images turned.
        FindRedCorner(onTheWire).Should().Be(redCorner);

        // The library sends the same JPEG in exactly the same reports.
        context.Encoder.Result = jpeg;
        context.Board.SetDisplayBitmap(display, KeyBitmap.Black);

        context.Hid.Reports.Should().HaveCount(recorded.Count);

        for (var i = 0; i < recorded.Count; i++)
        {
            Convert.ToHexString(context.Hid.Reports[i]).Should().Be(Convert.ToHexString(recorded[i]), $"report {i} is sent as it was recorded");
        }
    }

    [Theory]
    [InlineData("MK2", "bottom right")]
    [InlineData("Plus", "top left")]
    public void KeyImagesAreTurnedTheWayTheRecordedImagesWere(string device, string redCorner)
    {
        var context = new RecordedContext(GetHardware(device));
        var size = context.Board.Displays[0].Size;

        // Black with a red square in the top left quarter.
        var pixels = new byte[size.Width * size.Height * 3];

        for (var y = 0; y < size.Height / 2; y++)
        {
            for (var x = 0; x < size.Width / 2; x++)
            {
                pixels[(((y * size.Width) + x) * 3) + 2] = 0xFF;
            }
        }

        context.Board.SetKeyBitmap(0, KeyBitmap.Create.FromBgr24Array(size.Width, size.Height, pixels));

        var sent = KeyBitmap.Create.FromBgr24Array(size.Width, size.Height, context.Encoder.LastPixels);
        FindRedCorner(sent).Should().Be(redCorner);
    }

    [Fact]
    public void PlusReportsTwoKeysAtOnce()
    {
        var context = new RecordedContext(GetHardware("Plus"));

        // 146.849 s to 147.840 s: hold the top left key, press and release the one right of it.
        context.Receive(0x01, 0x00, 0x08, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x00, 0x08, 0x00, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x00, 0x08, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);

        context.Events.Should().Equal(
            "key 0 down",
            "button 0 down",
            "key 1 down",
            "button 1 down",
            "key 1 up",
            "button 1 up",
            "key 0 up",
            "button 0 up"
        );
    }

    [Fact]
    public void PlusReportsItsLastKeyInTheLastByte()
    {
        var context = new RecordedContext(GetHardware("Plus"));

        // 142.300 s: the key of row 2, column 4 was white and pressed.
        context.Receive(0x01, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01);
        context.Receive(0x01, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);

        context.Events.Should().Equal("key 7 down", "button 7 down", "key 7 up", "button 7 up");
    }

    [Fact]
    public void PlusReportsOneClickOfEachDial()
    {
        var context = new RecordedContext(GetHardware("Plus"));

        // 180.249 s and 184.699 s: dial 1 from the left, one click clockwise and one back.
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0x01, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0xFF, 0x00, 0x00, 0x00);

        // 214.749 s and 216.399 s: the same with dial 4.
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0x00, 0x00, 0x00, 0xFF);

        context.Events.Should().Equal("dial 0 steps 1", "dial 0 steps -1", "dial 3 steps 1", "dial 3 steps -1");
    }

    [Fact]
    public void PlusReportsSeveralStepsOfAFastSpinInOneReport()
    {
        var context = new RecordedContext(GetHardware("Plus"));

        // 266.049 s to 266.299 s: dial 1 was spun fast counterclockwise.
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0xFF, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0xFD, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0xFE, 0x00, 0x00, 0x00);

        context.Events.Should().Equal("dial 0 steps -1", "dial 0 steps -3", "dial 0 steps -2");
    }

    [Fact]
    public void PlusReportsADialThatIsTurnedWhilePushed()
    {
        var context = new RecordedContext(GetHardware("Plus"));

        // 275.779 s to 278.988 s: dial 1 pushed, three clicks clockwise, released.
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0x01, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0x01, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0x01, 0x00, 0x00, 0x00);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);

        // The buttons of the dials come after the eight keys.
        context.Events.Should().Equal(
            "button 8 down",
            "dial 0 steps 1",
            "dial 0 steps 1",
            "dial 0 steps 1",
            "button 8 up"
        );
    }

    [Fact]
    public void PlusDialsNeedThirtyStepsForAFullTurn()
    {
        var context = new RecordedContext(GetHardware("Plus"));

        // 235.149 s to 255.949 s: one slow full turn of dial 1 gave 30 reports of one step,
        // also in the recording on Linux (20261218-180907-library-stream-deck-plus).
        context.Board.Dials.Should().OnlyContain(d => d.StepsPerTurn == 30);
    }

    [Fact]
    public void PlusReportsTapsAndLongPressesOfTheTouchStrip()
    {
        var context = new RecordedContext(GetHardware("Plus"));

        // The device says that all three kinds of reports are 14 bytes long, and it sets the
        // byte in front of the position to 1 for a tap and a long press. Elgato's
        // documentation does not say what that byte is.

        // 293.269 s and 295.359 s: taps at the left and at the right end.
        context.Receive(0x01, 0x02, 0x0E, 0x00, 0x01, 0x01, 0x2C, 0x00, 0x37, 0x00);
        context.Receive(0x01, 0x02, 0x0E, 0x00, 0x01, 0x01, 0x1A, 0x03, 0x3B, 0x00);

        // 309.137 s: a finger held in the middle for two seconds.
        context.Receive(0x01, 0x02, 0x0E, 0x00, 0x02, 0x01, 0x95, 0x01, 0x29, 0x00);

        context.Events.Should().Equal(
            "touch 0 Tap 44,55 -> 44,55",
            "touch 0 Tap 794,59 -> 794,59",
            "touch 0 LongPress 405,41 -> 405,41"
        );
    }

    [Fact]
    public void PlusReportsSwipesOverTheTouchStrip()
    {
        var context = new RecordedContext(GetHardware("Plus"));

        // 312.653 s: a swipe from left to right. 315.461 s: one from right to left.
        context.Receive(0x01, 0x02, 0x0E, 0x00, 0x03, 0x00, 0xBB, 0x00, 0x39, 0x00, 0xF2, 0x00, 0x2B, 0x00);
        context.Receive(0x01, 0x02, 0x0E, 0x00, 0x03, 0x00, 0xB7, 0x02, 0x28, 0x00, 0x65, 0x02, 0x2B, 0x00);

        context.Events.Should().Equal(
            "touch 0 Flick 187,57 -> 242,43",
            "touch 0 Flick 695,40 -> 613,43"
        );
    }

    private static UsbHardwareIdAndDriver GetHardware(string device)
    {
        return device switch
        {
            "MK2" => Hardware.StreamDeckMK2.Internal(),
            "Plus" => Hardware.StreamDeckPlus.Internal(),
            _ => throw new ArgumentOutOfRangeException(nameof(device), device, "No recorded device has this name."),
        };
    }

    private static List<byte[]> ReadReports(string file, int reportLength)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "RecordedReports", file));

        (bytes.Length % reportLength).Should().Be(0, "the file has whole reports only");

        return [.. bytes.Chunk(reportLength)];
    }

    /// <summary>
    /// Reads an output report with a part of an image: "Update Key Image" (0x07) or
    /// "Update Partial Window Image" (0x0C) of Elgato's HID documentation.
    /// </summary>
    /// <exception cref="InvalidDataException">The report is no part of an image.</exception>
    private static (bool IsWindow, int Key, bool IsLast, byte[] Payload) ReadImageReport(byte[] report)
    {
        report[0].Should().Be(0x02);

        switch (report[1])
        {
            case OutputCommandKeyImage:
                var keyLength = BinaryPrimitives.ReadUInt16LittleEndian(report.AsSpan(4));
                return (false, report[2], report[3] != 0, report.AsSpan(8, keyLength).ToArray());

            case OutputCommandPartialWindowImage:
                var windowLength = BinaryPrimitives.ReadUInt16LittleEndian(report.AsSpan(13));
                return (true, -1, report[10] != 0, report.AsSpan(16, windowLength).ToArray());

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
    /// A board of the library for a device that is connected to nothing.
    /// </summary>
    private sealed class RecordedContext
    {
        public RecordedContext(UsbHardwareIdAndDriver hardware)
        {
            Hardware = hardware;
            Hid = new RecordedHid(hardware.Driver.ExpectedOutputReportLength);
            Board = new BasicHidClient(Hid, hardware.Layout, hardware.Driver, Encoder);

            Board.KeyStateChanged += (_, e) => Events.Add($"key {e.Key} {(e.IsDown ? "down" : "up")}");
            Board.ButtonStateChanged += (_, e) => Events.Add($"button {e.Button} {(e.IsDown ? "down" : "up")}");
            Board.DialRotated += (_, e) => Events.Add($"dial {e.Dial} steps {e.Steps}");

            Board.Touched += (_, e) => Events.Add(
                $"touch {e.TouchSurface} {e.Gesture} {e.Position.X},{e.Position.Y} -> {e.EndPosition.X},{e.EndPosition.Y}"
            );
        }

        public UsbHardwareIdAndDriver Hardware { get; }
        public RecordedHid Hid { get; }
        public BasicHidClient Board { get; }
        public FixedJpegEncoder Encoder { get; } = new();
        public List<string> Events { get; } = [];

        /// <summary>
        /// Lets the device send an input report: the given bytes, filled with zeros to the
        /// size of the reports of the device, as they were in the recordings.
        /// </summary>
        public void Receive(params byte[] start)
        {
            var report = new byte[Hardware.Driver.ExpectedInputReportLength];
            start.CopyTo(report, 0);

            Hid.Send(report);
        }
    }

    /// <summary>
    /// Returns a fixed JPEG and remembers the pixels of the last image it was given.
    /// </summary>
    private sealed class FixedJpegEncoder : IJpegEncoder
    {
        public byte[] Result { get; set; } = [0xFF, 0xD8, 0xFF, 0xD9];
        public byte[] LastPixels { get; private set; } = [];

        public byte[] Encode(ReadOnlySpan<byte> bitmapDataBgr24, int width, int height)
        {
            LastPixels = bitmapDataBgr24.ToArray();
            return Result;
        }
    }

    private sealed class RecordedHid : IStreamDeckHid
    {
        public RecordedHid(int outputReportLength)
        {
            OutputReportLength = outputReportLength;
        }

        public event EventHandler<ReportReceivedEventArgs> ReportReceived;

        public event EventHandler<ConnectionEventArgs> ConnectionStateChanged
        {
            add => _ = value;
            remove => _ = value;
        }

        public List<byte[]> Reports { get; } = [];
        public bool IsConnected => true;
        public int OutputReportLength { get; }

        public void Send(byte[] report)
        {
            ReportReceived?.Invoke(this, new ReportReceivedEventArgs(report));
        }

        public bool WriteFeature(byte[] featureData)
        {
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
            data = [];
            return false;
        }

        public void Dispose()
        {
            // Nothing to release.
        }
    }
}
