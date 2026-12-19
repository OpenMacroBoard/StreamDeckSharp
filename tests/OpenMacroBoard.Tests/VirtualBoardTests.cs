using AwesomeAssertions;
using OpenMacroBoard.SDK;
using OpenMacroBoard.SocketIO;
using OpenMacroBoard.VirtualBoard;
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace OpenMacroBoard.Tests;

/// <summary>
/// Runs the virtual board in the test process and talks to it like its two kinds of clients:
/// an application through SocketIO, and a browser page through the WebSocket.
/// </summary>
public class VirtualBoardTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task ViewerGetsTheBoardDescriptionFirstAndThenTheLogo()
    {
        await using var app = await StartBoardAsync();
        using var viewer = await Viewer.ConnectAsync(app);

        var first = await viewer.ReceiveAsync();

        first.Json.Should().NotBeNull();
        first.Json.RootElement.GetProperty("type").GetString().Should().Be("board");
        first.Json.RootElement.GetProperty("deviceName").GetString().Should().Be("Test Board");
        first.Json.RootElement.GetProperty("endpoint").GetString().Should().Be(app.BoardEndpoint.ToString());
        first.Json.RootElement.GetProperty("countX").GetInt32().Should().Be(3);
        first.Json.RootElement.GetProperty("countY").GetInt32().Should().Be(2);
        first.Json.RootElement.GetProperty("keySize").GetInt32().Should().Be(16);
        first.Json.RootElement.GetProperty("gapSize").GetInt32().Should().Be(4);

        // Every key arrives once. The board shows the logo, so not everything is black.
        var images = new Dictionary<int, Message>();

        while (images.Count < 6)
        {
            var message = await viewer.ReceiveAsync();

            if (message.Json is null)
            {
                images[message.KeyId] = message;
            }
        }

        images.Values.Should().Contain(image => image.Width == 16 && image.Height == 16 && !IsBlack(image.Rgba));
    }

    [Fact]
    public async Task ImageFromAnApplicationReachesTheViewer()
    {
        await using var app = await StartBoardAsync();
        using var viewer = await Viewer.ConnectAsync(app);
        using var board = OpenThroughSocketIO(app);

        board.SetKeyBitmap(4, KeyBitmap.Create.FromRgb(200, 100, 50));

        var image = await viewer.ReceiveUntilAsync(m => m.Json is null && m.KeyId == 4 && m.Width > 0 && m.Rgba[0] == 200);

        image.Rgba.AsSpan(0, 4).ToArray().Should().Equal(200, 100, 50, 255);
        image.Rgba.Should().HaveCount(image.Width * image.Height * 4);

        // The first image of an application replaces the logo, the other keys turn black.
        app.Board.GetKeyBitmap(0).Should().Be(KeyBitmap.Black);
    }

    [Fact]
    public async Task BrightnessFromAnApplicationReachesTheViewer()
    {
        await using var app = await StartBoardAsync();
        using var viewer = await Viewer.ConnectAsync(app);
        using var board = OpenThroughSocketIO(app);

        board.SetBrightness(30);

        var message = await viewer.ReceiveUntilAsync(
            m => m.Json?.RootElement.GetProperty("type").GetString() == "brightness"
                && m.Json.RootElement.GetProperty("percent").GetInt32() == 30
        );

        message.Should().NotBeNull();
    }

    [Fact]
    public async Task KeyOfAViewerReachesTheApplicationAndOtherViewers()
    {
        await using var app = await StartBoardAsync();
        using var presser = await Viewer.ConnectAsync(app);
        using var watcher = await Viewer.ConnectAsync(app);
        using var board = OpenThroughSocketIO(app);

        var events = new BlockingCollection<KeyEventArgs>();
        board.KeyStateChanged += (_, e) => events.Add(e);

        // Key events only reach an application and a page once the board has set up their
        // connections, which happens a moment after connecting. A brightness change that went
        // from the application to both pages proves that all three are set up.
        board.SetBrightness(37);
        await presser.ReceiveUntilAsync(IsBrightness37);
        await watcher.ReceiveUntilAsync(IsBrightness37);

        await presser.SendAsync("""{"type":"key","key":2,"down":true}""");

        Take(events).Should().BeEquivalentTo(new { Key = 2, IsDown = true });

        var seen = await watcher.ReceiveUntilAsync(m => m.Json?.RootElement.GetProperty("type").GetString() == "keyState");
        seen.Json.RootElement.GetProperty("key").GetInt32().Should().Be(2);
        seen.Json.RootElement.GetProperty("down").GetBoolean().Should().BeTrue();

        await presser.SendAsync("""{"type":"key","key":2,"down":false}""");

        Take(events).Should().BeEquivalentTo(new { Key = 2, IsDown = false });
    }

    [Fact]
    public async Task KeyStaysDownWhileAnyViewerHoldsItAndIsReleasedWhenThatViewerDisconnects()
    {
        await using var app = await StartBoardAsync();
        using var first = await Viewer.ConnectAsync(app);
        var second = await Viewer.ConnectAsync(app);

        var events = new BlockingCollection<KeyEventArgs>();
        app.Board.KeyStateChanged += (_, e) => events.Add(e);

        await first.SendAsync("""{"type":"key","key":1,"down":true}""");
        await second.SendAsync("""{"type":"key","key":1,"down":true}""");
        await WaitForAsync(() => app.Board.IsKeyDown(1));

        await first.SendAsync("""{"type":"key","key":1,"down":false}""");

        // Something else that is processed after the release, to know the release was handled.
        await first.SendAsync("""{"type":"key","key":0,"down":true}""");
        await WaitForAsync(() => app.Board.IsKeyDown(0));

        app.Board.IsKeyDown(1).Should().BeTrue("the second viewer still holds the key");

        second.Dispose();
        await WaitForAsync(() => !app.Board.IsKeyDown(1));

        // The board says that the key is up a moment before it raises the event for it.
        await WaitForAsync(() => events.Count == 3);

        events.Should().BeEquivalentTo(
            [
                new { Key = 1, IsDown = true },
                new { Key = 0, IsDown = true },
                new { Key = 1, IsDown = false },
            ],
            options => options.WithStrictOrdering()
        );
    }

    [Fact]
    public async Task InvalidMessagesOfAViewerAreIgnored()
    {
        await using var app = await StartBoardAsync();
        using var viewer = await Viewer.ConnectAsync(app);

        await viewer.SendAsync("not json");
        await viewer.SendAsync("""{"type":"key","key":99,"down":true}""");
        await viewer.SendAsync("""{"type":"key","key":"1","down":true}""");
        await viewer.SendAsync("""{"type":"key","key":1,"down":"yes"}""");
        await viewer.SendAsync(new string('x', 5000));
        await viewer.SendAsync("""{"type":"key","key":5,"down":true}""");

        await WaitForAsync(() => app.Board.IsKeyDown(5));

        for (var keyId = 0; keyId < 5; keyId++)
        {
            app.Board.IsKeyDown(keyId).Should().BeFalse();
        }
    }

    [Fact]
    public async Task PageIsServedAndRequestsOfOtherWebsitesAreRefused()
    {
        await using var app = await StartBoardAsync();
        using var http = new HttpClient { BaseAddress = app.PageUrl, Timeout = Timeout };
        var cancellationToken = TestContext.Current.CancellationToken;

        var page = await http.GetStringAsync("/", cancellationToken);
        page.Should().Contain("<canvas");

        using var glass = await http.GetAsync("/glassKey.png", cancellationToken);
        glass.StatusCode.Should().Be(HttpStatusCode.OK);

        using var foreignOrigin = new HttpRequestMessage(HttpMethod.Get, "/ws");
        foreignOrigin.Headers.Add("Origin", "http://other.example");
        using var foreignOriginResponse = await http.SendAsync(foreignOrigin, cancellationToken);
        foreignOriginResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var foreignHost = new HttpRequestMessage(HttpMethod.Get, "/");
        foreignHost.Headers.Host = "other.example";
        using var foreignHostResponse = await http.SendAsync(foreignHost, cancellationToken);
        foreignHostResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("--keysx", "0")]
    [InlineData("--keysize", "0")]
    [InlineData("--keygap", "-1")]
    [InlineData("--binding", "not-an-address")]
    [InlineData("--port", "65000")]
    public void InvalidSettingsAreRefused(string option, string value)
    {
        var options = new CommandLineOptions();

        switch (option)
        {
            case "--keysx":
                options.KeysX = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                break;
            case "--keysize":
                options.KeySize = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                break;
            case "--keygap":
                options.KeyGap = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                break;
            case "--binding":
                options.BindingIpAddress = value;
                break;
            default:
                // The page would get port 66000, which does not exist.
                options.Port = ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                break;
        }

        Program.TryCreateSettings(options, out _, out var error).Should().BeFalse();
        error.Should().NotBeEmpty();
    }

    [Fact]
    public void DefaultSettingsMatchTheOldVirtualBoard()
    {
        Program.TryCreateSettings(new CommandLineOptions(), out var settings, out _).Should().BeTrue();

        settings.DeviceName.Should().Be("Virtual Board - 5x3");
        settings.BindAddress.Should().Be(IPAddress.Loopback);
        settings.BoardPort.Should().Be(27621);
        settings.WebPort.Should().Be(28621);
        settings.KeySize.Should().Be(72);
        settings.KeyGap.Should().Be(25);
        settings.ShowBoardEndpoint.Should().BeTrue();
    }

    [Fact]
    public async Task BoardDescriptionListsDialsTouchStripAndTheirLinks()
    {
        await using var app = await StartBoardWithControlsAsync("Test Board");
        using var viewer = await Viewer.ConnectAsync(app);

        var root = (await viewer.ReceiveAsync()).Json.RootElement;

        // The keys are described by counts and sizes, the lists hold what is no key.
        var display = root.GetProperty("displays").EnumerateArray().Should().ContainSingle().Subject;
        display.GetProperty("id").GetInt32().Should().Be(6);
        display.GetProperty("pixelWidth").GetInt32().Should().Be(56);
        display.GetProperty("pixelHeight").GetInt32().Should().Be(10);

        var buttons = root.GetProperty("buttons").EnumerateArray().ToList();
        buttons.Select(b => b.GetProperty("id").GetInt32()).Should().Equal(6, 7);

        var dials = root.GetProperty("dials").EnumerateArray().ToList();
        dials.Select(d => d.GetProperty("id").GetInt32()).Should().Equal(0, 1);
        dials.Select(d => d.GetProperty("button").GetInt32()).Should().Equal(6, 7);
        dials.Select(d => d.GetProperty("stepsPerTurn").GetInt32()).Should().Equal(30, 30);

        var touchSurface = root.GetProperty("touchSurfaces").EnumerateArray().Should().ContainSingle().Subject;
        touchSurface.GetProperty("id").GetInt32().Should().Be(0);
        touchSurface.GetProperty("display").GetInt32().Should().Be(6);
        touchSurface.GetProperty("rangeX").GetInt32().Should().Be(56);
        touchSurface.GetProperty("rangeY").GetInt32().Should().Be(10);
    }

    [Fact]
    public async Task BoardWithoutExtrasDescribesNone()
    {
        await using var app = await StartBoardAsync();
        using var viewer = await Viewer.ConnectAsync(app);

        var root = (await viewer.ReceiveAsync()).Json.RootElement;

        root.GetProperty("displays").GetArrayLength().Should().Be(0);
        root.GetProperty("buttons").GetArrayLength().Should().Be(0);
        root.GetProperty("dials").GetArrayLength().Should().Be(0);
        root.GetProperty("touchSurfaces").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task ApplicationThatFindsTheBoardSeesItsDialsAndTouchStrip()
    {
        var name = "Controls " + Guid.NewGuid();
        await using var app = await StartBoardWithControlsAsync(name);
        using var board = OpenThroughDiscovery(name);

        board.Keys.Count.Should().Be(6);
        board.Displays.Should().HaveCount(7);
        board.Displays[6].Area.Should().Be(app.Board.Displays[6].Area);
        board.Displays[6].Size.Should().Be(new OmbSize(56, 10));
        board.Buttons.Should().HaveCount(8);
        board.Buttons[7].Display.Should().BeNull();
        board.Dials.Should().HaveCount(2);
        board.Dials[1].Button.Id.Should().Be(7);
        board.Dials[1].StepsPerTurn.Should().Be(30);
        board.Dials[1].Area.Should().Be(app.Board.Dials[1].Area);
        board.TouchSurfaces.Should().ContainSingle();
        board.TouchSurfaces[0].Display.Id.Should().Be(6);
        board.TouchSurfaces[0].Size.Should().Be(new OmbSize(56, 10));
    }

    [Fact]
    public async Task ImageForTheTouchStripReachesTheViewer()
    {
        var name = "Controls " + Guid.NewGuid();
        await using var app = await StartBoardWithControlsAsync(name);
        using var viewer = await Viewer.ConnectAsync(app);
        using var board = OpenThroughDiscovery(name);

        board.SetDisplayBitmap(6, KeyBitmap.Create.FromRgb(10, 200, 30));

        var image = await viewer.ReceiveUntilAsync(m => m.Json is null && m.KeyId == 6 && m.Rgba[1] == 200);

        // The image arrives in the size it was set with; the page scales it to the display.
        image.Rgba.AsSpan(0, 4).ToArray().Should().Equal(10, 200, 30, 255);
        image.Rgba.Should().HaveCount(image.Width * image.Height * 4);
        app.Board.GetDisplayBitmap(6).Width.Should().Be(image.Width);
    }

    [Fact]
    public async Task DialsButtonsAndTouchesOfAViewerReachTheApplicationAndOtherViewers()
    {
        var name = "Controls " + Guid.NewGuid();
        await using var app = await StartBoardWithControlsAsync(name);
        using var user = await Viewer.ConnectAsync(app);
        using var watcher = await Viewer.ConnectAsync(app);
        using var board = OpenThroughDiscovery(name);

        var events = new BlockingCollection<string>();
        board.KeyStateChanged += (_, e) => events.Add($"key {e.Key} {e.IsDown}");
        board.ButtonStateChanged += (_, e) => events.Add($"button {e.Button} {e.IsDown}");
        // Invariant, so that the turns are "-0.10" on every machine and not "-0,10" on a German one.
        board.DialRotated += (_, e) => events.Add(
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"dial {e.Dial} {e.Steps} {e.Turns:0.00}")
        );

        board.Touched += (_, e) => events.Add(
            $"touch {e.TouchSurface} {e.Gesture} {e.Position.X},{e.Position.Y} {e.EndPosition.X},{e.EndPosition.Y}"
        );

        board.SetBrightness(37);
        await user.ReceiveUntilAsync(IsBrightness37);
        await watcher.ReceiveUntilAsync(IsBrightness37);

        await user.SendAsync("""{"type":"dial","dial":1,"steps":-3}""");
        Take(events).Should().Be("dial 1 -3 -0.10");

        var seenDial = await watcher.ReceiveUntilAsync(m => IsOfType(m, "dial"));
        seenDial.Json.RootElement.GetProperty("dial").GetInt32().Should().Be(1);
        seenDial.Json.RootElement.GetProperty("steps").GetInt32().Should().Be(-3);

        // The button of the second dial: a button, but no key.
        await user.SendAsync("""{"type":"button","button":7,"down":true}""");
        Take(events).Should().Be("button 7 True");

        var seenButton = await watcher.ReceiveUntilAsync(m => IsOfType(m, "buttonState"));
        seenButton.Json.RootElement.GetProperty("button").GetInt32().Should().Be(7);
        seenButton.Json.RootElement.GetProperty("down").GetBoolean().Should().BeTrue();

        await user.SendAsync("""{"type":"button","button":7,"down":false}""");
        Take(events).Should().Be("button 7 False");

        await user.SendAsync("""{"type":"touch","surface":0,"gesture":"tap","x":12,"y":3}""");
        Take(events).Should().Be("touch 0 Tap 12,3 12,3");

        await user.SendAsync("""{"type":"touch","surface":0,"gesture":"longPress","x":55,"y":9}""");
        Take(events).Should().Be("touch 0 LongPress 55,9 55,9");

        await user.SendAsync("""{"type":"touch","surface":0,"gesture":"flick","x":5,"y":4,"endX":50,"endY":6}""");
        Take(events).Should().Be("touch 0 Flick 5,4 50,6");

        // A key is a key and a button.
        await user.SendAsync("""{"type":"key","key":2,"down":true}""");
        new[] { Take(events), Take(events) }.Should().BeEquivalentTo("key 2 True", "button 2 True");
    }

    [Fact]
    public async Task ApplicationThatOnlyKnowsKeysGetsOnlyKeyEvents()
    {
        // A reference made by hand describes keys only, like an application that was built
        // before boards had dials. It must keep working with a board that has more.
        await using var app = await StartBoardWithControlsAsync("Test Board");
        using var viewer = await Viewer.ConnectAsync(app);
        using var board = OpenThroughSocketIO(app);

        var events = new BlockingCollection<string>();
        board.KeyStateChanged += (_, e) => events.Add($"key {e.Key} {e.IsDown}");
        board.ButtonStateChanged += (_, e) => events.Add($"button {e.Button} {e.IsDown}");
        board.DialRotated += (_, _) => events.Add("dial");
        board.Touched += (_, _) => events.Add("touch");

        board.Dials.Should().BeEmpty();
        board.Displays.Should().HaveCount(6);

        board.SetBrightness(37);
        await viewer.ReceiveUntilAsync(IsBrightness37);

        await viewer.SendAsync("""{"type":"dial","dial":0,"steps":2}""");
        await viewer.SendAsync("""{"type":"button","button":6,"down":true}""");
        await viewer.SendAsync("""{"type":"touch","surface":0,"gesture":"tap","x":1,"y":1}""");
        await viewer.SendAsync("""{"type":"key","key":4,"down":true}""");

        new[] { Take(events), Take(events) }.Should().BeEquivalentTo("key 4 True", "button 4 True");
        events.Should().BeEmpty();
    }

    [Fact]
    public async Task InputForPartsTheBoardDoesNotHaveIsIgnored()
    {
        await using var app = await StartBoardWithControlsAsync("Test Board");
        using var viewer = await Viewer.ConnectAsync(app);

        var events = new BlockingCollection<string>();
        app.Board.ButtonStateChanged += (_, e) => events.Add($"button {e.Button} {e.IsDown}");
        app.Board.DialRotated += (_, e) => events.Add($"dial {e.Dial} {e.Steps}");
        app.Board.Touched += (_, _) => events.Add("touch");

        await viewer.SendAsync("""{"type":"dial","dial":2,"steps":1}""");
        await viewer.SendAsync("""{"type":"dial","dial":-1,"steps":1}""");
        await viewer.SendAsync("""{"type":"dial","dial":0,"steps":"1"}""");
        await viewer.SendAsync("""{"type":"dial","dial":0,"steps":0}""");
        await viewer.SendAsync("""{"type":"button","button":8,"down":true}""");
        await viewer.SendAsync("""{"type":"button","button":-1,"down":true}""");
        await viewer.SendAsync("""{"type":"touch","surface":1,"gesture":"tap","x":1,"y":1}""");
        await viewer.SendAsync("""{"type":"touch","surface":0,"gesture":"tap","x":56,"y":1}""");
        await viewer.SendAsync("""{"type":"touch","surface":0,"gesture":"tap","x":1,"y":-1}""");
        await viewer.SendAsync("""{"type":"touch","surface":0,"gesture":"wave","x":1,"y":1}""");
        await viewer.SendAsync("""{"type":"touch","surface":0,"gesture":"flick","x":1,"y":1}""");
        await viewer.SendAsync("""{"type":"touch","surface":0,"gesture":"flick","x":1,"y":1,"endX":1,"endY":10}""");

        // Far more steps than a hand could turn in one message are limited.
        await viewer.SendAsync("""{"type":"dial","dial":0,"steps":2000000}""");

        Take(events).Should().Be("dial 0 1000");
        events.Should().BeEmpty();
    }

    [Fact]
    public async Task ButtonOfADialIsReleasedWhenItsViewerDisconnects()
    {
        await using var app = await StartBoardWithControlsAsync("Test Board");
        var viewer = await Viewer.ConnectAsync(app);

        await viewer.SendAsync("""{"type":"button","button":6,"down":true}""");
        await WaitForAsync(() => app.Board.IsButtonDown(6));

        viewer.Dispose();

        await WaitForAsync(() => !app.Board.IsButtonDown(6));
    }

    [Theory]
    [InlineData("plus", 8, 9, 12, 4, 1)]
    [InlineData("PLUS-XL", 36, 37, 42, 6, 1)]
    [InlineData("neo", 8, 11, 10, 0, 0)]
    public void PresetsCreateBoardsLikeTheDevices(string preset, int keys, int displays, int buttons, int dials, int touchSurfaces)
    {
        var options = new CommandLineOptions { Preset = preset };

        Program.TryCreateSettings(options, out var settings, out _).Should().BeTrue();
        var layout = settings.CreateLayout();

        layout.Keys.Count.Should().Be(keys);
        layout.Displays.Should().HaveCount(displays);
        layout.Buttons.Should().HaveCount(buttons);
        layout.Dials.Should().HaveCount(dials);
        layout.TouchSurfaces.Should().HaveCount(touchSurfaces);

        // Nothing overlaps the keys.
        var keyArea = layout.Keys.Area;
        layout.Displays.Skip(keys).Should().OnlyContain(d => d.Area.Top >= keyArea.Bottom);
        layout.Dials.Should().OnlyContain(d => d.Area.Top >= keyArea.Bottom && d.Button != null);
    }

    [Fact]
    public void DialsAndTouchStripCanBeSetWithoutAPreset()
    {
        var options = new CommandLineOptions { KeysX = 3, KeysY = 1, Dials = 3, TouchStrip = 40 };

        Program.TryCreateSettings(options, out var settings, out _).Should().BeTrue();
        var layout = settings.CreateLayout();

        layout.Dials.Should().HaveCount(3);
        layout.TouchSurfaces.Should().ContainSingle();
        layout.TouchSurfaces[0].Size.Should().Be(new OmbSize(layout.Keys.Area.Width, 40));
        layout.TouchSurfaces[0].Display.Should().BeSameAs(layout.Displays[3]);
    }

    [Theory]
    [InlineData("deluxe", 0, 0)]
    [InlineData(null, -1, 0)]
    [InlineData(null, 33, 0)]
    [InlineData(null, 0, -1)]
    [InlineData(null, 0, 1025)]
    public void WrongOptionsForDialsTouchStripAndPresetAreRejected(string preset, int dials, int touchStrip)
    {
        var options = new CommandLineOptions { Preset = preset, Dials = dials, TouchStrip = touchStrip };

        Program.TryCreateSettings(options, out _, out var error).Should().BeFalse();
        error.Should().NotBeEmpty();
    }

    private static bool IsOfType(Message message, string type)
    {
        return message.Json is not null && message.Json.RootElement.GetProperty("type").GetString() == type;
    }

    private static bool IsBrightness37(Message message)
    {
        return message.Json is not null
            && message.Json.RootElement.GetProperty("type").GetString() == "brightness"
            && message.Json.RootElement.GetProperty("percent").GetInt32() == 37;
    }

    private static Task<VirtualBoardApp> StartBoardAsync()
    {
        // Port zero: the operating system chooses free ports, so tests can run side by side.
        return VirtualBoardApp.StartAsync(new VirtualBoardSettings
        {
            DeviceName = "Test Board",
            BoardPort = 0,
            WebPort = 0,
            KeysX = 3,
            KeysY = 2,
            KeySize = 16,
            KeyGap = 4,
        });
    }

    /// <summary>
    /// 3x2 keys of 16 pixels like the board of the other tests, with a touch strip
    /// (56 x 10, display 6) and two dials (their buttons are button 6 and 7).
    /// </summary>
    private static Task<VirtualBoardApp> StartBoardWithControlsAsync(string deviceName)
    {
        return VirtualBoardApp.StartAsync(new VirtualBoardSettings
        {
            DeviceName = deviceName,
            BoardPort = 0,
            WebPort = 0,
            KeysX = 3,
            KeysY = 2,
            KeySize = 16,
            KeyGap = 4,
            Dials = 2,
            TouchStripHeight = 10,
        });
    }

    /// <summary>
    /// Opens a board the way applications usually do: found by its announcements in the
    /// network, which is also how an application learns what a board has besides keys.
    /// </summary>
    private static IMacroBoard OpenThroughDiscovery(string deviceName)
    {
        IDeviceReference found = null;
        using var listener = new SocketIOBoardListener();

        using var subscription = listener.Subscribe(new DeviceObserver(report =>
        {
            if (report.Connected && report.DeviceReference is SocketIODeviceReference reference && reference.DeviceName == deviceName)
            {
                Volatile.Write(ref found, reference);
            }
        }));

        SpinWait.SpinUntil(() => Volatile.Read(ref found) is not null, Timeout);

        var deviceReference = Volatile.Read(ref found);
        deviceReference.Should().NotBeNull("the board announces itself in the network");

        return deviceReference.Open();
    }

    private static string Take(BlockingCollection<string> events)
    {
        events.TryTake(out var item, Timeout).Should().BeTrue("an event was expected");
        return item;
    }

    private static IMacroBoard OpenThroughSocketIO(VirtualBoardApp app)
    {
        var layout = new GridKeyLayout(3, 2, 16, 4);
        return new SocketIODeviceReference("Test Board", app.BoardEndpoint, layout).Open();
    }

    private static KeyEventArgs Take(BlockingCollection<KeyEventArgs> events)
    {
        events.TryTake(out var item, Timeout).Should().BeTrue("a key event was expected");
        return item;
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var end = DateTime.UtcNow + Timeout;

        while (!condition())
        {
            (DateTime.UtcNow < end).Should().BeTrue("the expected state was not reached in time");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private static bool IsBlack(byte[] rgba)
    {
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i] != 0 || rgba[i + 1] != 0 || rgba[i + 2] != 0)
            {
                return false;
            }
        }

        return true;
    }

    private sealed class DeviceObserver(Action<DeviceStateReport> onNext) : IObserver<DeviceStateReport>
    {
        public void OnCompleted()
        {
            // Nothing to do.
        }

        public void OnError(Exception error)
        {
            // Nothing to do.
        }

        public void OnNext(DeviceStateReport value)
        {
            onNext(value);
        }
    }

    /// <summary>
    /// A message of the server: either JSON, or the image of a key or another display.
    /// </summary>
    private sealed record Message(JsonDocument Json, int KeyId, int Width, int Height, byte[] Rgba);

    /// <summary>
    /// What the browser page is for the server: a WebSocket client.
    /// </summary>
    private sealed class Viewer : IDisposable
    {
        private readonly ClientWebSocket socket = new();

        public static async Task<Viewer> ConnectAsync(VirtualBoardApp app)
        {
            var viewer = new Viewer();
            var url = new UriBuilder(app.PageUrl) { Scheme = "ws", Path = "/ws" }.Uri;

            using var timeout = new CancellationTokenSource(Timeout);
            await viewer.socket.ConnectAsync(url, timeout.Token);

            return viewer;
        }

        public async Task SendAsync(string text)
        {
            using var timeout = new CancellationTokenSource(Timeout);
            await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, endOfMessage: true, timeout.Token);
        }

        public async Task<Message> ReceiveUntilAsync(Func<Message, bool> isWanted)
        {
            while (true)
            {
                var message = await ReceiveAsync();

                if (isWanted(message))
                {
                    return message;
                }
            }
        }

        public async Task<Message> ReceiveAsync()
        {
            using var timeout = new CancellationTokenSource(Timeout);
            using var content = new MemoryStream();
            var buffer = new byte[16 * 1024];

            while (true)
            {
                var result = await socket.ReceiveAsync(buffer.AsMemory(), timeout.Token);
                await content.WriteAsync(buffer.AsMemory(0, result.Count), timeout.Token);

                if (!result.EndOfMessage)
                {
                    continue;
                }

                var bytes = content.ToArray();

                if (result.MessageType == WebSocketMessageType.Text)
                {
                    return new Message(JsonDocument.Parse(bytes), -1, 0, 0, []);
                }

                bytes[0].Should().Be(1, "key images are the only binary messages");

                return new Message(
                    null,
                    BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(1)),
                    BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(3)),
                    BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(5)),
                    bytes[7..]
                );
            }
        }

        public void Dispose()
        {
            // Like a closed browser tab: the connection just ends.
            socket.Abort();
            socket.Dispose();
        }
    }
}
