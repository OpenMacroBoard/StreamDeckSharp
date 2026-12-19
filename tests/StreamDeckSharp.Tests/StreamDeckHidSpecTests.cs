using AwesomeAssertions;
using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StreamDeckSharp.Tests;

/// <summary>
/// Tests for devices with more than keys (dials, touch strip, info screen, touch sensors).
/// The bytes in these tests are typed from the tables of Elgato's Stream Deck HID API
/// documentation (https://docs.elgato.com/streamdeck/hid/), not recorded from devices and
/// not produced by the code under test. They check that the code does what the
/// documentation says, which is not proof that it works with the real devices. For the
/// devices that were recorded, <see cref="RecordedDeviceTests"/> has that proof.
/// </summary>
public class StreamDeckHidSpecTests
{
    private static readonly byte[] FakeJpeg = [0xCA, 0xFE, 0xBA, 0xBE];

    [Fact]
    public void PlusDescribesItsKeysWindowAndDials()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);
        var board = context.Board;

        board.Keys.Count.Should().Be(8);

        // The keys, and the window above the dials.
        board.Displays.Should().HaveCount(9);
        board.Displays[8].Size.Should().Be(new OmbSize(800, 100));

        // The keys, and the push buttons of the four dials.
        board.Buttons.Should().HaveCount(12);
        board.Buttons.Skip(8).Should().OnlyContain(b => b.Display == null);

        board.Dials.Should().HaveCount(4);
        board.Dials.Select(d => d.Button.Id).Should().Equal(8, 9, 10, 11);

        board.TouchSurfaces.Should().ContainSingle();
        board.TouchSurfaces[0].Display.Should().BeSameAs(board.Displays[8]);
        board.TouchSurfaces[0].Size.Should().Be(new OmbSize(800, 100));
    }

    [Fact]
    public void PlusXLDescribesItsKeysWindowAndDials()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlusXL);
        var board = context.Board;

        board.Keys.Count.Should().Be(36);
        board.Displays.Should().HaveCount(37);
        board.Displays[36].Size.Should().Be(new OmbSize(1200, 100));
        board.Buttons.Should().HaveCount(42);
        board.Dials.Should().HaveCount(6);
        board.TouchSurfaces.Should().ContainSingle();
    }

    [Fact]
    public void NeoDescribesItsKeysInfoScreenAndSensors()
    {
        using var context = new SpecContext(Hardware.StreamDeckNeo);
        var board = context.Board;

        board.Keys.Count.Should().Be(8);

        // The keys, the info screen and the lights of the two sensors.
        board.Displays.Should().HaveCount(11);
        board.Displays[8].Size.Should().Be(new OmbSize(248, 58));
        board.Displays[9].Size.Should().Be(new OmbSize(1, 1));
        board.Displays[10].Size.Should().Be(new OmbSize(1, 1));

        // The keys and the two sensors.
        board.Buttons.Should().HaveCount(10);
        board.Buttons[8].Display.Should().BeSameAs(board.Displays[9]);
        board.Buttons[9].Display.Should().BeSameAs(board.Displays[10]);

        board.Dials.Should().BeEmpty();
        board.TouchSurfaces.Should().BeEmpty();
    }

    [Fact]
    public void KeyOnlyDeviceHasOneDisplayAndOneButtonPerKey()
    {
        using var context = new SpecContext(Hardware.StreamDeckMK2);
        var board = context.Board;

        board.Displays.Should().HaveCount(15);
        board.Buttons.Should().HaveCount(15);
        board.Buttons.Select(b => b.Display.Id).Should().Equal(Enumerable.Range(0, 15));
        board.Dials.Should().BeEmpty();
        board.TouchSurfaces.Should().BeEmpty();

        var act = () => board.SetDisplayBitmap(15, KeyBitmap.Black);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void PlusButtonReportPressesKeys()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);

        // Report 0x01, command 0x00 (buttons), length 8, then one byte for each key.
        context.Receive(0x01, 0x00, 0x08, 0x00, 0, 0, 1, 0, 0, 0, 0, 0);
        context.Receive(0x01, 0x00, 0x08, 0x00, 0, 0, 1, 0, 0, 0, 0, 1);
        context.Receive(0x01, 0x00, 0x08, 0x00, 0, 0, 0, 0, 0, 0, 0, 1);

        context.Events.Should().Equal(
            "key 2 down",
            "button 2 down",
            "key 7 down",
            "button 7 down",
            "key 2 up",
            "button 2 up"
        );
    }

    [Fact]
    public void PlusEncoderReportPressesTheButtonsOfTheDials()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);

        // Report 0x01, command 0x03 (encoders), length 5, type 0x00 (buttons), one byte for each dial.
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x00, 0, 1, 0, 0);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x00, 0, 1, 0, 1);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x00, 0, 0, 0, 0);

        // The buttons of the dials come after the eight keys, and they are no keys.
        context.Events.Should().Equal(
            "button 9 down",
            "button 11 down",
            "button 9 up",
            "button 11 up"
        );
    }

    [Fact]
    public void PlusEncoderReportTurnsTheDials()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);

        // Type 0x01 (rotate), one signed byte for each dial, positive is clockwise.
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0x01, 0xFF, 0x00, 0xFB);

        context.Events.Should().Equal(
            "dial 0 steps 1",
            "dial 1 steps -1",
            "dial 3 steps -5"
        );
    }

    [Fact]
    public void DialEventsTellTheShareOfAFullTurn()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);
        var turns = new List<double>();
        context.Board.DialRotated += (_, e) => turns.Add(e.Turns);

        var stepsPerTurn = context.Board.Dials[0].StepsPerTurn;
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, (byte)stepsPerTurn, 0, 0, 0);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0, 0xFF, 0, 0);

        turns.Should().HaveCount(2);
        turns[0].Should().Be(1.0);
        turns[1].Should().BeApproximately(-1.0 / stepsPerTurn, 1e-12);
    }

    [Fact]
    public void PlusXLEncoderReportHasSixDials()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlusXL);

        context.Receive(0x01, 0x03, 0x07, 0x00, 0x01, 0, 0, 0, 0, 0, 0x02);
        context.Receive(0x01, 0x03, 0x07, 0x00, 0x00, 1, 0, 0, 0, 0, 0);

        // 36 keys, so the button of the first dial is button 36.
        context.Events.Should().Equal("dial 5 steps 2", "button 36 down");
    }

    [Fact]
    public void PlusTouchReportsBecomeGestures()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);

        // Report 0x01, command 0x02 (touch), length, type, one unused byte, X and Y
        // (16 bit, low byte first), and for a flick the position where it ended.
        context.Receive(0x01, 0x02, 0x0A, 0x00, 0x01, 0x00, 0x23, 0x01, 0x45, 0x00);
        context.Receive(0x01, 0x02, 0x0A, 0x00, 0x02, 0x00, 0x1F, 0x03, 0x63, 0x00);
        context.Receive(0x01, 0x02, 0x0E, 0x00, 0x03, 0x00, 0x64, 0x00, 0x32, 0x00, 0x58, 0x02, 0x28, 0x00);

        context.Events.Should().Equal(
            "touch 0 Tap 291,69 -> 291,69",
            "touch 0 LongPress 799,99 -> 799,99",
            "touch 0 Flick 100,50 -> 600,40"
        );
    }

    [Fact]
    public void NeoButtonReportContainsTheSensorsAfterTheKeys()
    {
        using var context = new SpecContext(Hardware.StreamDeckNeo);

        // Eight keys, then the two sensors.
        context.Receive(0x01, 0x00, 0x0A, 0x00, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        context.Receive(0x01, 0x00, 0x0A, 0x00, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0);
        context.Receive(0x01, 0x00, 0x0A, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1);

        // The sensors are buttons, but no keys.
        context.Events.Should().Equal(
            "key 0 down",
            "button 0 down",
            "button 8 down",
            "key 0 up",
            "button 0 up",
            "button 9 down"
        );
    }

    [Fact]
    public void NeoIgnoresTouchAndEncoderReports()
    {
        using var context = new SpecContext(Hardware.StreamDeckNeo);

        context.Receive(0x01, 0x02, 0x0A, 0x00, 0x01, 0x00, 0x23, 0x01, 0x45, 0x00);
        context.Receive(0x01, 0x03, 0x05, 0x00, 0x01, 0x01, 0xFF, 0x00, 0xFB);

        context.Events.Should().BeEmpty();
    }

    [Fact]
    public void PlusKeyImageUsesTheButtonImageCommandWithoutRotation()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);

        context.Board.SetKeyBitmap(5, TopLeftRed(120, 120));

        // Command 0x07: key index, "done" flag, chunk size and chunk index (16 bit each).
        context.Reports.Should().ContainSingle();
        context.Reports[0].Should().HaveCount(1024);
        context.Reports[0].Take(12).Should().Equal(0x02, 0x07, 0x05, 0x01, 0x04, 0x00, 0x00, 0x00, 0xCA, 0xFE, 0xBA, 0xBE);

        // The + shows images as they are: the red pixel stays at the top left.
        context.Encoder.Calls.Should().Equal((120, 120, "first"));
    }

    [Fact]
    public void PlusXLKeyImageIsRotatedCounterclockwise()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlusXL);

        context.Board.SetKeyBitmap(35, TopLeftRed(112, 112));

        context.Reports.Should().ContainSingle();
        context.Reports[0].Take(8).Should().Equal(0x02, 0x07, 0x23, 0x01, 0x04, 0x00, 0x00, 0x00);

        // Turned by 90 degrees counterclockwise, the top left pixel ends at the bottom left:
        // the first pixel of the last row.
        context.Encoder.Calls.Should().Equal((112, 112, "last row"));
    }

    [Fact]
    public void PlusWindowImageUsesThePartialWindowCommand()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);

        context.Board.SetDisplayBitmap(8, TopLeftRed(800, 100));

        // Command 0x0C: X, Y, width, height (16 bit each, low byte first), "done" flag,
        // chunk index and chunk size (16 bit each), one unused byte, then the image data.
        context.Reports.Should().ContainSingle();
        context.Reports[0].Should().HaveCount(1024);
        context.Reports[0].Take(2).Should().Equal(0x02, 0x0C);
        context.Reports[0].Skip(2).Take(4).Should().Equal(0x00, 0x00, 0x00, 0x00);
        context.Reports[0].Skip(6).Take(4).Should().Equal(0x20, 0x03, 0x64, 0x00);
        context.Reports[0].Skip(10).Take(6).Should().Equal(0x01, 0x00, 0x00, 0x04, 0x00, 0x00);
        context.Reports[0].Skip(16).Take(4).Should().Equal(0xCA, 0xFE, 0xBA, 0xBE);

        context.Encoder.Calls.Should().Equal((800, 100, "first"));
        context.Features.Should().BeEmpty();
    }

    [Fact]
    public void PlusWindowImageIsSplitIntoChunks()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);

        // 16 bytes of each 1024 byte report are the header, so 1008 bytes of data fit.
        context.Encoder.Result = Enumerable.Range(0, 2500).Select(i => (byte)(i % 251)).ToArray();

        context.Board.SetDisplayBitmap(8, KeyBitmap.Create.FromRgb(1, 2, 3));

        context.Reports.Should().HaveCount(3);

        // "done" flag, chunk index, chunk size
        context.Reports[0].Skip(10).Take(5).Should().Equal(0x00, 0x00, 0x00, 0xF0, 0x03);
        context.Reports[1].Skip(10).Take(5).Should().Equal(0x00, 0x01, 0x00, 0xF0, 0x03);
        context.Reports[2].Skip(10).Take(5).Should().Equal(0x01, 0x02, 0x00, 0xE4, 0x01);

        var sent = context.Reports[0].Skip(16)
            .Concat(context.Reports[1].Skip(16))
            .Concat(context.Reports[2].Skip(16).Take(484));

        sent.Should().Equal(context.Encoder.Result);
    }

    [Fact]
    public void PlusXLWindowImageIsRotatedButKeepsItsLogicalSize()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlusXL);

        context.Board.SetDisplayBitmap(36, TopLeftRed(1200, 100));

        // Width 1200 (0x04B0) and height 100: the size as the user sees it.
        context.Reports.Should().ContainSingle();
        context.Reports[0].Take(10).Should().Equal(0x02, 0x0C, 0x00, 0x00, 0x00, 0x00, 0xB0, 0x04, 0x64, 0x00);

        // The image data is turned like the key images of this device.
        context.Encoder.Calls.Should().Equal((100, 1200, "last row"));
    }

    [Fact]
    public void NeoWindowImageUsesTheFullWindowCommandAndIsRotated()
    {
        using var context = new SpecContext(Hardware.StreamDeckNeo);

        context.Board.SetDisplayBitmap(8, TopLeftRed(248, 58));

        // Command 0x0B: one unused byte, "done" flag, chunk size and chunk index (16 bit each).
        context.Reports.Should().ContainSingle();
        context.Reports[0].Should().HaveCount(1024);
        context.Reports[0].Take(12).Should().Equal(0x02, 0x0B, 0x00, 0x01, 0x04, 0x00, 0x00, 0x00, 0xCA, 0xFE, 0xBA, 0xBE);

        // Turned by 180 degrees, the top left pixel is the last one.
        context.Encoder.Calls.Should().Equal((248, 58, "last"));
    }

    [Fact]
    public void WindowImagesOfOtherSizesAreScaled()
    {
        using var context = new SpecContext(Hardware.StreamDeckNeo);

        context.Board.SetDisplayBitmap(8, KeyBitmap.Create.FromRgb(10, 20, 30));

        context.Encoder.Calls.Should().ContainSingle();
        context.Encoder.Calls[0].Width.Should().Be(248);
        context.Encoder.Calls[0].Height.Should().Be(58);
    }

    [Fact]
    public void NeoSensorLightsAreFilledWithOneColor()
    {
        using var context = new SpecContext(Hardware.StreamDeckNeo);

        context.Board.SetDisplayBitmap(9, KeyBitmap.Create.FromRgb(0xFF, 0x80, 0x10));
        context.Board.SetDisplayBitmap(10, KeyBitmap.Create.FromRgb(0x01, 0x02, 0x03));

        // Feature report 0x03, command 0x06 (fill key with a color): index, red, green, blue.
        // The sensors follow the eight keys, so they are index 8 and 9.
        context.Features.Should().HaveCount(2);
        context.Features[0].Should().Equal(0x03, 0x06, 0x08, 0xFF, 0x80, 0x10);
        context.Features[1].Should().Equal(0x03, 0x06, 0x09, 0x01, 0x02, 0x03);

        context.Reports.Should().BeEmpty();
        context.Encoder.Calls.Should().BeEmpty();
    }

    [Fact]
    public void KeysAreDisplaysWithTheSameNumber()
    {
        using var viaKey = new SpecContext(Hardware.StreamDeckPlus);
        using var viaDisplay = new SpecContext(Hardware.StreamDeckPlus);

        viaKey.Board.SetKeyBitmap(3, TopLeftRed(120, 120));
        viaDisplay.Board.SetDisplayBitmap(3, TopLeftRed(120, 120));

        viaDisplay.Reports.Should().ContainSingle();
        viaDisplay.Reports[0].Should().Equal(viaKey.Reports[0]);
    }

    [Fact]
    public void DisplayAndKeyNumbersOutOfRangeAreRejected()
    {
        using var context = new SpecContext(Hardware.StreamDeckPlus);
        var board = context.Board;

        ((Action)(() => board.SetDisplayBitmap(9, KeyBitmap.Black))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => board.SetDisplayBitmap(-1, KeyBitmap.Black))).Should().Throw<ArgumentOutOfRangeException>();

        // The window is a display, but no key.
        ((Action)(() => board.SetKeyBitmap(8, KeyBitmap.Black))).Should().Throw<ArgumentOutOfRangeException>();

        context.Reports.Should().BeEmpty();
    }

    [Fact]
    public void Module6UsesTheMiniProtocolWithItsOwnReportSizes()
    {
        var hardware = Hardware.StreamDeckModule6.Internal();

        hardware.UsbIds.Should().ContainSingle().Which.UsbProductId.Should().Be(0x00B8);
        hardware.Keys.Count.Should().Be(6);
        hardware.Driver.FirmwareVersionFeatureId.Should().Be(0xA1);
        hardware.Driver.ExpectedFeatureReportLength.Should().Be(32);
        hardware.Driver.ExpectedInputReportLength.Should().Be(65);
    }

    /// <summary>
    /// A bitmap that is black except for one red pixel at the top left, so a test can tell
    /// how it was turned.
    /// </summary>
    private static KeyBitmap TopLeftRed(int width, int height)
    {
        var pixels = new byte[width * height * 3];
        pixels[2] = 0xFF;

        return KeyBitmap.Create.FromBgr24Array(width, height, pixels);
    }

    private sealed class SpecContext : IDisposable
    {
        private readonly UsbHardwareIdAndDriver hardware;

        public SpecContext(IUsbHidHardware publicHardware)
        {
            hardware = publicHardware.Internal();
            Hid = new RecordingHid(hardware.Driver.ExpectedOutputReportLength);
            Board = new BasicHidClient(Hid, hardware.Layout, hardware.Driver, Encoder);

            Board.KeyStateChanged += (_, e) => Events.Add($"key {e.Key} {(e.IsDown ? "down" : "up")}");
            Board.ButtonStateChanged += (_, e) => Events.Add($"button {e.Button} {(e.IsDown ? "down" : "up")}");
            Board.DialRotated += (_, e) => Events.Add($"dial {e.Dial} steps {e.Steps}");

            Board.Touched += (_, e) => Events.Add(
                $"touch {e.TouchSurface} {e.Gesture} {e.Position.X},{e.Position.Y} -> {e.EndPosition.X},{e.EndPosition.Y}"
            );
        }

        public BasicHidClient Board { get; }
        public List<string> Events { get; } = [];
        public PixelFindingJpegEncoder Encoder { get; } = new();
        public List<byte[]> Reports => Hid.Reports;
        public List<byte[]> Features => Hid.Features;

        private RecordingHid Hid { get; }

        /// <summary>
        /// Lets the device send an input report: the given bytes, filled with zeros to the
        /// size of the reports of the device.
        /// </summary>
        public void Receive(params byte[] start)
        {
            var report = new byte[hardware.Driver.ExpectedInputReportLength];
            start.CopyTo(report, 0);

            Hid.Send(report);
        }

        public void Dispose()
        {
            // Disposing the board would write the logo to the device, which is of no use here.
        }
    }

    /// <summary>
    /// Returns a fixed "JPEG" and remembers the size of each image and where its one red
    /// pixel was.
    /// </summary>
    private sealed class PixelFindingJpegEncoder : IJpegEncoder
    {
        public List<(int Width, int Height, string Red)> Calls { get; } = [];

        public byte[] Result { get; set; } = FakeJpeg;

        public byte[] Encode(ReadOnlySpan<byte> bitmapDataBgr24, int width, int height)
        {
            bitmapDataBgr24.Length.Should().Be(width * height * 3);

            var lastPixel = (width * height) - 1;
            var lastRow = (height - 1) * width;

            var red = "none";

            foreach (var (name, pixel) in new[] { ("first", 0), ("last", lastPixel), ("last row", lastRow), ("first row end", width - 1) })
            {
                if (red == "none" && IsRed(bitmapDataBgr24, pixel))
                {
                    red = name;
                }
            }

            Calls.Add((width, height, red));
            return Result;
        }

        private static bool IsRed(ReadOnlySpan<byte> bgr, int pixel)
        {
            return bgr[(pixel * 3) + 2] > 0x80;
        }
    }

    private sealed class RecordingHid : IStreamDeckHid
    {
        public RecordingHid(int outputReportLength)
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
            data = [];
            return false;
        }

        public void Dispose()
        {
            // Nothing to release.
        }
    }
}
