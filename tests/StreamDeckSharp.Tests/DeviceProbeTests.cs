using AwesomeAssertions;
using OpenMacroBoard.SDK;
using StreamDeckSharp.DeviceProbe;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xunit;

namespace StreamDeckSharp.Tests;

/// <summary>
/// The probe tool (tools/StreamDeckSharp.DeviceProbe) with devices that only exist here.
/// They answer the way a person would who looks at the device.
/// </summary>
public class DeviceProbeTests
{
    [Fact]
    public void ADeviceWithTheMainProtocolIsFoundOut()
    {
        var device = new SimulatedDevice(5, 3, isMain: true)
        {
            ImageSize = 72,
            OrientationThatLooksRight = 2,
        };

        var report = device.RunProbe();

        Result(report, "Keys").Should().Be("5 columns, 3 rows");
        Result(report, "Key reports").Should().StartWith("main protocol");
        Result(report, "Key numbers in reports").Should().StartWith("row by row from the top left");
        Result(report, "Images").Should().StartWith("main protocol, JPEG").And.EndWith("96 x 96 pixels");
        Result(report, "Image orientation").Should().Contain("turned 180 degrees");
        Result(report, "Image size").Should().Be("72 x 72 pixels");
        Result(report, "Key numbers for images").Should().Be("the same as in the reports");
        Result(report, "Colors").Should().Be("right");
        Result(report, "Brightness").Should().Be("works");
        Result(report, "Logo").Should().Be("works");
        Result(report, "Other input").Should().StartWith("2 reports");
        Result(report, "Other screens").Should().Be("800 x 100 pixels with command 0x0C (as the Stream Deck +): fills the screen");
        Result(report, "Library").Should().Be("does not know this device yet");

        // The simulated person sees gaps of 30 and 20 pixels, with an eye that is one pixel unsure.
        var (gapX, lowX, highX) = ReadGap(Result(report, "Gap between columns"));
        var (gapY, lowY, highY) = ReadGap(Result(report, "Gap between rows"));

        gapX.Should().BeApproximately(30, 2);
        gapY.Should().BeApproximately(20, 2);
        (lowX - 1).Should().BeLessThanOrEqualTo(30);
        (highX + 1).Should().BeGreaterThanOrEqualTo(30);
        (lowY - 1).Should().BeLessThanOrEqualTo(20);
        (highY + 1).Should().BeGreaterThanOrEqualTo(20);
        (highX - lowX).Should().BeLessThan(10, "the answers narrow the gap down");

        report.OtherInputReports.Should().Contain(l => l.Contains("0103", StringComparison.Ordinal));
        device.KeyImagesSent.Should().BeGreaterThan(100);
        device.LastFeatureReport.Should().StartWith([0x03, 0x02], "the logo is shown at the end");
    }

    [Fact]
    public void ADeviceOfTheMiniFamilyIsFoundOut()
    {
        var device = new SimulatedDevice(3, 2, isMain: false)
        {
            ImageSize = 80,
            OrientationThatLooksRight = 5,
            FeatureReportLength = 17,
        };

        var report = device.RunProbe();

        Result(report, "Keys").Should().Be("3 columns, 2 rows");
        Result(report, "Key reports").Should().Be("one byte for each key, the first at offset 1");
        Result(report, "Images").Should().StartWith("Mini protocol, BMP");
        Result(report, "Image orientation").Should().Contain("mirrored").And.Contain("turned 90 degrees");
        Result(report, "Image size").Should().Be("80 x 80 pixels");
        Result(report, "Other screens").Should().StartWith("not tried");
    }

    [Fact]
    public void WrongProtocolsAreWrittenDownAndTheNextIsTried()
    {
        // Reports that are long enough for the main protocol, but only the Mini protocol shows images.
        var device = new SimulatedDevice(3, 2, isMain: false) { ImageSize = 80 };

        var report = device.RunProbe();

        report.Findings.Count(f => f.Step == "Images" && f.Result.StartsWith("nothing to see with: main protocol", StringComparison.Ordinal)).Should().Be(5);
        report.Findings.Should().Contain(f => f.Step == "Images" && f.Result.StartsWith("Mini protocol", StringComparison.Ordinal));
    }

    [Fact]
    public void KeysThatAreNotSeenEndTheRunWithWhatTheDeviceSent()
    {
        // As seen with a Stream Deck XL: the keys of the first half sent reports in which nothing is pressed.
        var device = new SimulatedDevice(5, 3, isMain: true) { BrokenKeys = 7 };

        var report = device.RunProbe();

        Result(report, "Keys").Should().Be("not every key was seen when it was pressed");
        report.Problem.Should().StartWith("Keys:");
        report.Findings.Single(f => f.Step == "Keys").Note.Should().Contain("then only zeros").And.Contain("[11]=01");
    }

    [Fact]
    public void SlipsAndAnUnsureEyeMakeTheRangeWiderButNotTheGapWrong()
    {
        // Every sixth answer of the gap test is the wrong one, and the eye is two pixels unsure.
        var device = new SimulatedDevice(8, 4, isMain: true) { ImageSize = 96, EyeNoise = 2, SlipEvery = 6 };

        var report = device.RunProbe();
        var (gapX, lowX, highX) = ReadGap(Result(report, "Gap between columns"));
        var (gapY, lowY, highY) = ReadGap(Result(report, "Gap between rows"));

        gapX.Should().BeApproximately(30, 4);
        gapY.Should().BeApproximately(20, 4);
        (lowX - 1).Should().BeLessThanOrEqualTo(30);
        (highX + 1).Should().BeGreaterThanOrEqualTo(30);
        (lowY - 1).Should().BeLessThanOrEqualTo(20);
        (highY + 1).Should().BeGreaterThanOrEqualTo(20);

        Result(report, "Gap between columns").Should().NotContain(" 0 against it", "the slips are counted");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(32)]
    [InlineData(99)]
    [InlineData(150)]
    public void TheEstimatorFindsEveryGapFromAnswersOfAPerfectEye(double real)
    {
        var estimator = new GapEstimator(192);
        var random = new Random(1);

        while (!estimator.IsDone)
        {
            var (lower, higher) = estimator.NextPair(random);
            var answer = Math.Abs(real - lower) < Math.Abs(real - higher) ? GapAnswer.First : GapAnswer.Second;

            estimator.Answer(lower, higher, 1, Math.Abs(Math.Abs(real - lower) - Math.Abs(real - higher)) < 0.5 ? GapAnswer.Same : answer);
        }

        estimator.Mean.Should().BeApproximately(real, 1.5);
        estimator.Range().Low.Should().BeLessThanOrEqualTo(real + 0.5);
        estimator.Range().High.Should().BeGreaterThanOrEqualTo(real - 0.5);
        estimator.Count.Should().BeLessThanOrEqualTo(45);
    }

    [Fact]
    public void EveryKeyOfAGapQuestionShowsItsLineAndTheLineMovesOnlyAfterTheGap()
    {
        var random = new Random(3);

        for (var question = 0; question < 200; question++)
        {
            var isAcross = question % 2 == 0;
            var drawing = GapDrawing.Create(new KeyGrid(8, 4, 0, 1, 8), 96, isAcross, 40, question % 30, random);

            drawing.Keys.Should().HaveCountGreaterThanOrEqualTo(2);
            drawing.Controls.Should().HaveCount(3).And.NotIntersectWith(drawing.Keys);
            drawing.JumpPerPixel.Should().BeGreaterThan(0);

            // The first key is the same for every width; the key after the first gap is not.
            Pixels(drawing.Draw(0, 20)).Should().Equal(Pixels(drawing.Draw(0, 40)));
            Pixels(drawing.Draw(1, 20)).Should().NotEqual(Pixels(drawing.Draw(1, 40)));

            for (var index = 0; index < drawing.Keys.Count; index++)
            {
                Pixels(drawing.Draw(index, 40)).Should().Contain(b => b != 0, "every key has a part of the line");
            }
        }
    }

    [Fact]
    public void KeysAreFoundOnTheWholeScreen()
    {
        // The screen is 1024 x 600; the columns begin at 14 and are 32 or 33 apart. The rows are all at the top, as on a
        // device with a strip below its keys: they begin at 12 and are 20 apart.
        var device = new SimulatedDevice(8, 4, isMain: true) { ImageSize = 96, PanelWidth = 1024, PanelHeight = 600, SlipEvery = 9 };

        var report = device.RunProbe();

        Result(report, "Whole screen image").Should().Be("works: 1024 x 600 pixels with command 0x08, turned 180 degrees (Rotate180)");

        var columns = Result(report, "Columns on the screen");
        var rows = Result(report, "Rows on the screen");

        NumberAfter(columns, "the first begins at x = ").Should().BeApproximately(14, 1);
        NumberAfter(columns, "the last at x = ").Should().BeApproximately(912, 1);
        NumberAfter(columns, ": gap ").Should().BeApproximately(32.3, 0.3);

        // Asked for every column and row, it finds the two gaps that are wider.
        Result(report, "Every column on the screen").Should().Be("they begin at x = 14, 142, 270, 399, 527, 655, 784, 912; the gaps are 32, 32, 33, 32, 32, 33, 32");
        Result(report, "Every row on the screen").Should().Be("they begin at y = 12, 128, 244, 360; the gaps are 20, 20, 20");
        NumberAfter(rows, "the first begins at y = ").Should().BeApproximately(12, 1);
        NumberAfter(rows, "the last at y = ").Should().BeApproximately(360, 1);
        NumberAfter(rows, ": gap ").Should().BeApproximately(20, 0.5);

        // The other screen is found on the whole screen too.
        var other = Result(report, "Other screen on the whole screen");

        other.Should().StartWith("800 x 100 pixels, it begins at x = ");
        NumberAfter(other, "it begins at x = ").Should().BeApproximately(100, 1);
        NumberAfter(other, " and y = ").Should().BeApproximately(480, 1);

        // The test by eye is still asked for after it.
        Result(report, "Gap between columns").Should().Contain("pixels, between");
    }

    [Fact]
    public void TouchButtonsTheirLightsAndAnInfoScreenAreFoundOut()
    {
        // As the Stream Deck Neo: two touch buttons that are reported after the keys, and between them a screen
        // that only takes an image for all of it and wants it turned like the images of the keys.
        var device = new SimulatedDevice(4, 2, isMain: true)
        {
            ImageSize = 96,
            OrientationThatLooksRight = 2,
            OtherButtons = 2,
            PanelWidth = 480,
            PanelHeight = 320,
            WindowCommand = 0x0B,
            WindowWidth = 248,
            WindowHeight = 58,
            WindowX = 116,
            WindowY = 262,
            WindowOrientationThatLooksRight = 2,
            SaysItsSizes = true,
        };

        var report = device.RunProbe();

        Result(report, "Keys").Should().Be("4 columns, 2 rows");
        report.Findings.Single(f => f.Step == "Key reports").Note.Should().Be("2 more buttons than keys");

        Result(report, "Other buttons").Should().Be("2, with the numbers 8, 9 in the key reports (in the order they were used, which should be from left to right)");
        Result(report, "Lights of the other buttons").Should().StartWith("work with \"Fill Button with Color\"");
        device.ButtonColors.Should().Equal(["08FF0000", "0900FF00", "08000000", "09000000"], "the first is made red and the second green, and then both dark again");

        // The size the device says is tried first, so nothing is sent that it does not show.
        report.Findings.Where(f => f.Step == "Other screens").Should().ContainSingle()
            .Which.Result.Should().Be("248 x 58 pixels with command 0x0B (as the Stream Deck Neo): fills the screen");

        report.Findings.Single(f => f.Step == "Other screen orientation").Result.Should().Be("before it is sent, an image has to be turned 180 degrees (Rotate180)");
        report.Findings.Single(f => f.Step == "Other screen orientation").Note.Should().Be("the same as the images of the keys");

        Result(report, "Other screen on the whole screen").Should().Be("248 x 58 pixels; of the whole screen it shows x = 116 to 363 (248 pixels) and y = 262 to 319 (58 pixels)");
        ReportWriter.ToMarkdown(report).Should().Contain("screen 480 x 320, other screen 248 x 58 |");
    }

    [Fact]
    public void AScreenThatShowsItsImageTurnedIsAskedAbout()
    {
        // The strip is filled by the first image, but only the fourth way to turn it can be read.
        var device = new SimulatedDevice(5, 3, isMain: true) { OrientationThatLooksRight = 2, WindowOrientationThatLooksRight = 6 };

        var finding = device.RunProbe().Findings.Single(f => f.Step == "Other screen orientation");

        finding.Result.Should().Be("before it is sent, an image has to be mirrored left to right (FlipHorizontal), then turned 180 degrees (Rotate180)");
        finding.Note.Should().Be("DIFFERENT: the images of the keys have to be turned 180 degrees (Rotate180)");
    }

    [Fact]
    public void ADeviceWithoutAnImageForTheWholeScreenSaysSo()
    {
        var report = new SimulatedDevice(8, 4, isMain: true) { ImageSize = 96 }.RunProbe();

        Result(report, "Whole screen image").Should().Be("does not work with 800 x 480, 1024 x 600, 1280 x 800");
        report.Findings.Should().NotContain(f => f.Step == "Columns on the screen");
    }

    [Fact]
    public void TheFirstStreamDeckGetsItsOwnProtocolBeforeAnyOther()
    {
        var device = new SimulatedDevice(5, 3, isMain: false) { IsOriginal = true, FeatureReportLength = 17 };

        var report = device.RunProbe();

        Result(report, "Images").Should().StartWith("protocol of the first Stream Deck, BMP");
        device.ImagesInAnotherProtocol.Should().Be(0, "an image in a protocol the device does not know shows as stripes");
        Result(report, "Whole screen image").Should().StartWith("not tried");
    }

    [Fact]
    public void EscapeEndsTheRunAndKeepsWhatIsKnown()
    {
        var device = new SimulatedDevice(5, 3, isMain: true) { EscapeAt = "FIT" };

        var report = device.RunProbe();

        Result(report, "Image size").Should().Be("72 x 72 pixels");
        Result(report, "Run").Should().Be("stopped with ESC before the end");
        report.Findings.Should().NotContain(f => f.Step == "Colors");
    }

    [Theory]
    [InlineData(0, 4, 10, 14, 5, 3, true)] // Stream Deck MK.2
    [InlineData(4, 0, 14, 10, 5, 3, false)] // original Stream Deck: each row from the right
    [InlineData(0, 2, 0, 2, 3, 1, true)] // one row, as the Pedal
    [InlineData(0, 6, 2, 8, 3, 3, false)] // numbered along the columns
    [InlineData(0, 0, 0, 0, 1, 1, true)]
    public void TheGridIsWorkedOutFromItsCorners(int topLeft, int topRight, int bottomLeft, int bottomRight, int countX, int countY, bool isRowByRow)
    {
        var grid = KeyGrid.FromCorners(topLeft, topRight, bottomLeft, bottomRight);

        grid.Should().NotBeNull();
        grid.CountX.Should().Be(countX);
        grid.CountY.Should().Be(countY);
        grid.IsRowByRowFromTopLeft.Should().Be(isRowByRow);

        grid.DeviceIndex(0).Should().Be(topLeft);
        grid.DeviceIndex(countX - 1).Should().Be(topRight);
        grid.DeviceIndex(grid.Count - 1).Should().Be(bottomRight);
        grid.Position(bottomLeft).Should().Be(grid.Count - countX);
        grid.Position(grid.Count + 20).Should().BeNull();
    }

    [Fact]
    public void CornersThatAreNoGridAreRefused()
    {
        KeyGrid.FromCorners(0, 4, 10, 13).Should().BeNull();
        KeyGrid.FromCorners(0, 3, 7, 10).Should().BeNull();
    }

    [Fact]
    public void AKeyReportOfTheMiniIsNotTakenForTheMainProtocol()
    {
        // The second key of a Mini is pressed: 01 00 01 looks like the beginning of a main protocol report.
        byte[][] reports = [Report(17, 0x01, 0x00, 0x01), Report(17, 0x01), Report(17, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01), Report(17, 0x01)];

        var format = InputReader.FindFormat(reports);

        format.Should().Be(new InputFormat(2, 5, false));
        InputReader.FirstPressed(format, reports[2]).Should().Be(4);
    }

    [Fact]
    public void TheMainProtocolSaysHowManyButtonsThereAre()
    {
        // As recorded from a Stream Deck +: eight keys, and a dial report in between.
        byte[][] reports = [Report(512, 0x01, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x01), Report(512, 0x01, 0x03, 0x05, 0x00, 0x01, 0x01), Report(512, 0x01, 0x00, 0x08, 0x00)];

        var format = InputReader.FindFormat(reports);

        format.Should().Be(new InputFormat(4, 8, true));
        InputReader.FirstPressed(format, reports[0]).Should().Be(3);
        InputReader.FirstPressed(format, reports[1]).Should().BeNull("it is a dial report");
    }

    [Fact]
    public void TextsFitOnTheSmallestKeys()
    {
        // Every text the probe puts on a key has to be readable on 72 pixels: drawn whole,
        // and each pixel of a letter at least two pixels wide and high.
        foreach (var text in new[] { "NAMES\nWRONG", "OTHER\nLCD\nTOO", "PRESS", "AGAIN", "144", "ALL\nOF IT", "SEEN\n12", "LIGHT\nUP", "OTHER\nCOLOR", "READS\nWELL", "SOME\nWHITE", "NOT\nTHERE" })
        {
            var pixelsOfLetters = text
                .Where(c => c != '\n')
                .Sum(c => Enumerable.Range(0, 35).Count(i => PixelFont.IsSet(c, i % 5, i / 5)));

            var lit = CountLitPixels(new Canvas(72, 72).Text(text, Rgb.White));
            var scale = (int)Math.Sqrt(lit / (double)pixelsOfLetters);

            scale.Should().BeGreaterThanOrEqualTo(2, $"\"{text}\" has to be readable");
            lit.Should().Be(pixelsOfLetters * scale * scale, $"\"{text}\" has to be drawn whole");
        }
    }

    [Fact]
    public void TheReportIsReadableAndHasNoSerialNumberUnlessAskedFor()
    {
        var device = new SimulatedDevice(5, 3, isMain: true);

        var markdown = ReportWriter.ToMarkdown(device.RunProbe());

        markdown.Should().Contain("| Vendor ID, product ID | `0x0FD9`, `0x1234` |");
        markdown.Should().Contain("| Keys | 5 columns, 3 rows |  |");
        markdown.Should().Contain("| Serial number (USB) | (left out) |");
        markdown.Should().NotContain("SERIAL123");
    }

    private static string Result(ProbeReport report, string step)
    {
        return report.Findings.Last(f => f.Step.StartsWith(step, StringComparison.Ordinal) && (f.Step.Length == step.Length || f.Step[step.Length] == ' ')).Result;
    }

    /// <summary>
    /// Reads "30 pixels, between 28.5 and 31 (...)".
    /// </summary>
    private static (double Gap, double Low, double High) ReadGap(string result)
    {
        var words = result.Split(' ');

        return (
            double.Parse(words[0], CultureInfo.InvariantCulture),
            double.Parse(words[3], CultureInfo.InvariantCulture),
            double.Parse(words[5], CultureInfo.InvariantCulture));
    }

    private static byte[] Report(int length, params byte[] start)
    {
        var report = new byte[length];
        start.CopyTo(report, 0);
        return report;
    }

    private static double NumberAfter(string text, string before)
    {
        var rest = text[(text.IndexOf(before, StringComparison.Ordinal) + before.Length)..];
        return double.Parse(rest.Split(' ')[0], CultureInfo.InvariantCulture);
    }

    private static byte[] Pixels(Canvas canvas)
    {
        IKeyBitmapDataAccess data = canvas.ToBitmap();
        return data.GetData().ToArray();
    }

    private static int CountLitPixels(Canvas canvas)
    {
        IKeyBitmapDataAccess data = canvas.ToBitmap();
        return data.GetData().ToArray().Count(b => b != 0) / 3;
    }

    /// <summary>
    /// A device and the person in front of it. The person presses what a careful person would:
    /// the answer that is true for this device.
    /// </summary>
    private sealed class SimulatedDevice : IProbeTarget, IProbeConsole
    {
        private readonly int countX;
        private readonly int countY;
        private readonly bool isMain;
        private readonly Queue<byte[]> input = new();
        private readonly Queue<ConsoleKey> keyboard = new();
        private readonly Random chance = new(12345);
        private bool lastImageWasForThisDevice;
        private bool lastWindowImageWasForThisDevice;
        private int cornersAsked;
        private int keysPressed;
        private double? widthToTake;
        private bool isSameToTheEye;
        private int gapQuestions;

        public SimulatedDevice(int countX, int countY, bool isMain)
        {
            this.countX = countX;
            this.countY = countY;
            this.isMain = isMain;
        }

        public int ImageSize { get; init; } = 72;
        public int OrientationThatLooksRight { get; init; }
        public int FeatureReportLength { get; init; } = 32;

        /// <summary>
        /// Gets a value indicating whether the device is of the kind of the first Stream Deck.
        /// </summary>
        public bool IsOriginal { get; init; }

        public int ImagesInAnotherProtocol { get; private set; }
        public int PanelWidth { get; init; }
        public int PanelHeight { get; init; }

        /// <summary>
        /// Gets how exactly the person sees whether a line meets itself behind a gap, in pixels.
        /// </summary>
        public double EyeNoise { get; init; } = 1;

        /// <summary>
        /// Gets after how many questions of the gap test the person takes the wrong drawing by mistake. 0 for never.
        /// </summary>
        public int SlipEvery { get; init; }

        /// <summary>
        /// Gets the number of keys, counted from the first, that send a report in which nothing is pressed.
        /// </summary>
        public int BrokenKeys { get; init; }

        /// <summary>
        /// Gets the name of a key: when it is to be pressed, ESC is pressed on the keyboard.
        /// </summary>
        public string EscapeAt { get; init; }

        /// <summary>
        /// Gets the number of buttons that are no keys. The device reports them after its keys.
        /// </summary>
        public int OtherButtons { get; init; }

        /// <summary>
        /// Gets the command that fills the screen that is not a key: 0x0C for a part of it, 0x0B for all of it.
        /// </summary>
        public byte WindowCommand { get; init; } = 0x0C;

        public int WindowWidth { get; init; } = 800;
        public int WindowHeight { get; init; } = 100;

        /// <summary>
        /// Gets where the screen that is not a key begins on the whole screen.
        /// </summary>
        public int WindowX { get; init; } = 100;

        public int WindowY { get; init; } = 480;
        public int WindowOrientationThatLooksRight { get; init; }

        /// <summary>
        /// Gets a value indicating whether the device gives its sizes in the report 0x08.
        /// </summary>
        public bool SaysItsSizes { get; init; }

        /// <summary>
        /// Gets the colors that were set with "Fill Button with Color": the number of the button, red, green, blue.
        /// </summary>
        public List<string> ButtonColors { get; } = [];

        public int KeyImagesSent { get; private set; }
        public byte[] LastFeatureReport { get; private set; } = [];
        public string LastError => string.Empty;

        private int ButtonsInReports => (countX * countY) + OtherButtons;

        public ProbeReport RunProbe()
        {
            var probe = new Probe(this, this) { PageShown = Answer, Random = new Random(4711) };
            return probe.Run(includeSerialNumber: false);
        }

        public DeviceFacts ReadFacts(bool includeSerialNumber)
        {
            return new DeviceFacts
            {
                VendorId = 0x0FD9,
                OutputReportLength = IsOriginal ? 8191 : 1024,
                ProductId = 0x1234,
                ProductName = "Simulated Deck",
                UsbSerialNumber = includeSerialNumber ? "SERIAL123" : "(left out)",
                FeatureReportLength = FeatureReportLength,
            };
        }

        public void ReadFeatureReports(DeviceFacts facts, bool includeSerialNumber, bool onlyUnitInformation)
        {
            keysPressed.Should().BeGreaterThan(0, "nothing is read from the device before its keys were tried");

            if (SaysItsSizes)
            {
                // As the Neo: the row with the other screen is counted too.
                facts.UnitInformation = new UnitInformation(countY + 1, countX, ImageSize, ImageSize, PanelWidth, PanelHeight, WindowWidth, WindowHeight);
            }
        }

        public bool TryReadInput(TimeSpan timeout, out byte[] report)
        {
            return input.TryDequeue(out report);
        }

        public bool Write(byte[] report)
        {
            // The first Stream Deck takes an image in two reports of 7819 bytes; the others take reports of 1024 bytes.
            var isForOriginal = report.Length == 7819;

            if (!isForOriginal)
            {
                report.Should().HaveCount(1024);
            }
            else if (!IsOriginal)
            {
                return false;
            }

            // 02 07: "Update Key Image" of the main protocol. 02 01: an image for the Mini family or the first Stream Deck.
            if (report[0] == 0x02 && report[1] is 0x07 or 0x01)
            {
                // What is not for this device shows as stripes at best.
                lastImageWasForThisDevice = IsOriginal ? isForOriginal : (report[1] == 0x07) == isMain;
                ImagesInAnotherProtocol += lastImageWasForThisDevice ? 0 : 1;
                KeyImagesSent++;
            }

            // 02 0B: an image for all of the other screen. 02 0C: for a part of it, with the size at offset 6.
            if (report[0] == 0x02 && report[1] is 0x0B or 0x0C)
            {
                lastWindowImageWasForThisDevice = report[1] == WindowCommand && (report[1] == 0x0B || (report[6] | (report[7] << 8)) == WindowWidth);
            }

            return true;
        }

        public bool WriteFeature(byte[] report)
        {
            LastFeatureReport = report;

            if (report[0] == 0x03 && report[1] == 0x06)
            {
                ButtonColors.Add(Convert.ToHexString(report[2..6]));
            }

            return true;
        }

        public IMacroBoard OpenWithLibrary()
        {
            return null;
        }

        public void Dispose()
        {
            // Nothing to free.
        }

        public void Say(string text)
        {
            text.Should().NotBeNullOrWhiteSpace();

            // First every key is pressed once, and the computer counts them.
            if (text.Contains("Is that the number of keys", StringComparison.Ordinal))
            {
                text.Should().Contain($"saw {countX * countY - BrokenKeys} different keys");
                keyboard.Enqueue(BrokenKeys == 0 ? ConsoleKey.Y : ConsoleKey.N);
            }
            else if (text.Contains($"Different keys seen: {keysPressed - Math.Min(keysPressed, BrokenKeys)}\n", StringComparison.Ordinal))
            {
                if (keysPressed == countX * countY)
                {
                    keyboard.Enqueue(ConsoleKey.Enter);
                }
                else
                {
                    Press(keysPressed);
                }

                keysPressed++;
            }

            // The four corners, in the order the probe asks for them.
            if (text.Contains("corner of the device", StringComparison.Ordinal))
            {
                var last = (countX * countY) - 1;
                var corners = new[] { 0, countX - 1, last - (countX - 1), last };

                // As seen with a Stream Deck XL: reports in which nothing is pressed come first.
                input.Enqueue(Report(isMain ? 512 : 17, 0x01, 0x00, isMain ? (byte)ButtonsInReports : (byte)0));
                Press(corners[cornersAsked++]);
            }
        }

        public bool TryReadKey(out ConsoleKey key)
        {
            return keyboard.TryDequeue(out key);
        }

        public void Wait(TimeSpan time)
        {
            // Nobody has to see anything here.
        }

        /// <summary>
        /// What is true on this device: gaps of 30 and 20 pixels, and on the screen 14 pixels before
        /// the first column and 32 or 33 between columns, 12 before the first row and 20 between rows.
        /// </summary>
        private double RealValue(string[] question)
        {
            if (question[0] == "GAP")
            {
                return question[1] == "X" ? 30 : 20;
            }

            var index = int.Parse(question[2], CultureInfo.InvariantCulture);

            // The other screen: 800 x 100 pixels that begin at 100, 480 on the whole screen, if nothing else is said.
            if (question[1] is "WX" or "WY")
            {
                return question[1] == "WX" ? WindowX : WindowY;
            }

            if (question[1] != "X")
            {
                return 12 + (20 * index);
            }

            // Two gaps between columns are one pixel wider: after the third and after the sixth column.
            var wider = (index >= 3 ? 1 : 0) + (index >= 6 ? 1 : 0);
            return 14 + (32 * index) + wider;
        }

        private void Answer(IReadOnlyDictionary<string, int> keys)
        {
            // The gap test. The other drawing has to be looked at before one can be taken.
            var question = keys.Keys.FirstOrDefault(k => k.StartsWith("GAP:", StringComparison.Ordinal) || k.StartsWith("PLACE:", StringComparison.Ordinal));
            var panelQuestion = keys.Keys.FirstOrDefault(k => k.StartsWith("PANEL:", StringComparison.Ordinal));
            var halfQuestion = keys.Keys.FirstOrDefault(k => k.StartsWith("HALF:", StringComparison.Ordinal));

            // The screen is white up to a place: more white than black if the middle of the keys is before it.
            if (halfQuestion is not null)
            {
                var half = halfQuestion.Split(':');
                var index = int.Parse(half[2], CultureInfo.InvariantCulture);
                var extent = half[1] switch { "WX" => WindowWidth, "WY" => WindowHeight, _ => ImageSize };
                var middle = (index * ImageSize) + RealValue(["PLACE", half[1], half[2]]) + (extent / 2.0);

                Press(keys[middle < int.Parse(half[3], CultureInfo.InvariantCulture) ? "WHITE" : "BLACK"]);
                return;
            }

            // The whole screen is white before a place (BEGIN) or from it on (END): white is seen on the other
            // screen if one of its pixels is white.
            if (keys.Keys.FirstOrDefault(k => k.StartsWith("EDGE:", StringComparison.Ordinal)) is { } edgeQuestion)
            {
                var edge = edgeQuestion.Split(':');
                var at = int.Parse(edge[3], CultureInfo.InvariantCulture);
                var first = edge[1] == "X" ? WindowX : WindowY;
                var end = first + (edge[1] == "X" ? WindowWidth : WindowHeight);

                var isWhiteSeen = edge[2] == "BEGIN" ? at > first : at < end;

                Press(keys[isWhiteSeen ? "WHITE" : "BLACK"]);
                return;
            }

            // The buttons that are no keys are used from left to right, then DONE is pressed.
            if (keys.ContainsKey("BUTTONS"))
            {
                for (var button = 0; button < OtherButtons; button++)
                {
                    Press((countX * countY) + button);
                }

                Press(keys["DONE"]);
                return;
            }

            // The image for the whole screen: seen in the bottom right corner if it has the size of the screen.
            if (panelQuestion is not null)
            {
                if (panelQuestion == $"PANEL:{PanelWidth}:{PanelHeight}")
                {
                    Press((countX * countY) - 1);
                }
                else
                {
                    keyboard.Enqueue(ConsoleKey.N);
                }

                return;
            }

            if (question is null && keys.Count == 1 && keys.TryGetValue("OTHER", out var other))
            {
                widthToTake = null;
                isSameToTheEye = false;
                Press(other);
                return;
            }

            if (question is not null)
            {
                var parts = question.Split(':');
                var isPlace = parts[0] == "PLACE";
                var shown = double.Parse(parts[isPlace ? 3 : 2], CultureInfo.InvariantCulture);
                var hidden = double.Parse(parts[isPlace ? 4 : 3], CultureInfo.InvariantCulture);

                if (widthToTake is null && !isSameToTheEye)
                {
                    // How much more the hidden drawing jumps than the shown one, as this person sees it.
                    var real = RealValue(parts);
                    var jump = isPlace ? 1 : double.Parse(parts[4], CultureInfo.InvariantCulture);
                    var seen = (jump * (Math.Abs(real - hidden) - Math.Abs(real - shown))) + (EyeNoise * NextGaussian());

                    gapQuestions++;

                    // A slip: the wrong one is taken.
                    seen = SlipEvery > 0 && gapQuestions % SlipEvery == 0 ? -seen : seen;

                    isSameToTheEye = Math.Abs(seen) < 0.6;
                    widthToTake = seen > 0 ? shown : hidden;
                }

                var take = Math.Abs((widthToTake ?? shown) - shown) < 0.01 ? "TAKE" : "OTHER";
                Press(keys[isSameToTheEye ? "SAME" : take]);
                return;
            }

            // What a person would press, the first that is on the keys right now.
            var wanted = new[]
            {
                $"F{OrientationThatLooksRight}", $"{ImageSize}", "PRESS", "FIT", "SEEN", "LIT", "DONE", "TOO", "FULL", $"UPRIGHT{WindowOrientationThatLooksRight}", "TURN", "DARK", "POSITIONS", "ALL", "WINDOW", "GAPS", "GOOD", "PINK", Probe.StartKey, Probe.MoreKey,
            };

            var name = wanted.First(keys.ContainsKey);

            if (name == EscapeAt)
            {
                keyboard.Enqueue(ConsoleKey.Escape);
                return;
            }

            switch (name)
            {
                case "PINK" when !lastImageWasForThisDevice:
                    keyboard.Enqueue(ConsoleKey.N);
                    return;

                case "FULL" when !lastWindowImageWasForThisDevice:
                    // Nothing came on the other screen.
                    Press(keys["DARK"]);
                    return;

                case "DONE" when isMain:
                    // A dial is turned and a screen is touched before DONE is pressed.
                    input.Enqueue(Report(512, 0x01, 0x03, 0x05, 0x00, 0x01, 0x01));
                    input.Enqueue(Report(512, 0x01, 0x02, 0x0E, 0x00, 0x01, 0x01, 0x64, 0x00, 0x32));
                    break;
            }

            Press(keys[name]);
        }

        private double NextGaussian()
        {
            return Math.Sqrt(-2 * Math.Log(1 - chance.NextDouble())) * Math.Cos(2 * Math.PI * chance.NextDouble());
        }

        private void Press(int key)
        {
            var count = ButtonsInReports;
            var offset = isMain ? 4 : 1;
            var released = new byte[isMain ? 512 : 17];
            released[0] = 0x01;

            if (isMain)
            {
                released[2] = (byte)count;
            }

            var pressed = (byte[])released.Clone();
            pressed[offset + key] = key < BrokenKeys ? (byte)0 : (byte)1;

            input.Enqueue(pressed);
            input.Enqueue(released);
        }
    }
}
