using AwesomeAssertions;
using OpenMacroBoard.SDK;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenMacroBoard.Tests;

/// <summary>
/// Tests for what a board can have besides keys: displays, buttons, dials and touch surfaces.
/// </summary>
public class BoardControlsTests
{
    private static readonly KeyBitmap Red = KeyBitmap.Create.FromRgb(255, 0, 0);
    private static readonly KeyBitmap Green = KeyBitmap.Create.FromRgb(0, 255, 0);

    [Fact]
    public void LayoutOfKeysHasOneDisplayAndOneButtonForEachKey()
    {
        var keys = new GridKeyLayout(3, 2, 16, 4);

        var layout = BoardLayout.FromKeys(keys);

        layout.Keys.Should().BeSameAs(keys);
        layout.Displays.Should().HaveCount(6);
        layout.Buttons.Should().HaveCount(6);
        layout.Dials.Should().BeEmpty();
        layout.TouchSurfaces.Should().BeEmpty();
        layout.Area.Should().Be(keys.Area);

        for (var keyId = 0; keyId < 6; keyId++)
        {
            layout.Displays[keyId].Id.Should().Be(keyId);
            layout.Displays[keyId].Area.Should().Be(keys[keyId]);
            layout.Displays[keyId].Size.Should().Be(new OmbSize(16, 16));
            layout.Buttons[keyId].Id.Should().Be(keyId);
            layout.Buttons[keyId].Area.Should().Be(keys[keyId]);
            layout.Buttons[keyId].Display.Should().BeSameAs(layout.Displays[keyId]);
        }
    }

    [Fact]
    public void BuilderNumbersTheOtherPartsAfterTheKeysAndLinksThem()
    {
        var layout = CreateLayoutWithEverything();

        // 6 keys, the strip and the light of the sensor
        layout.Displays.Select(d => d.Id).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);
        layout.Displays[6].Size.Should().Be(new OmbSize(56, 10));
        layout.Displays[7].Size.Should().Be(new OmbSize(1, 1));
        layout.Displays[7].Area.Should().Be(new OmbRectangle(0, 50, 10, 10));

        // 6 keys, the sensor, the button of the first dial
        layout.Buttons.Select(b => b.Id).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);
        layout.Buttons[6].Display.Should().BeSameAs(layout.Displays[7]);
        layout.Buttons[7].Display.Should().BeNull();

        layout.Dials.Select(d => d.Id).Should().Equal(0, 1);
        layout.Dials[0].Button.Should().BeSameAs(layout.Buttons[7]);
        layout.Dials[0].StepsPerTurn.Should().Be(30);
        layout.Dials[1].Button.Should().BeNull("the second dial can not be pressed");
        layout.Dials[1].StepsPerTurn.Should().Be(24);

        layout.TouchSurfaces.Should().ContainSingle();
        layout.TouchSurfaces[0].Display.Should().BeSameAs(layout.Displays[6]);
        layout.TouchSurfaces[0].Size.Should().Be(new OmbSize(560, 100));

        // The area of the board contains everything.
        layout.Area.Should().Be(new OmbRectangle(0, 0, 56, 80));
    }

    [Fact]
    public void BuilderRejectsWhatCanNotBe()
    {
        var builder = new BoardLayoutBuilder(new GridKeyLayout(3, 2, 16, 4));
        var other = new BoardLayoutBuilder(new GridKeyLayout(3, 2, 16, 4));

        var foreignDisplay = other.AddDisplay(new OmbRectangle(0, 40, 10, 10));
        var foreignButton = other.AddButton(new OmbRectangle(0, 40, 10, 10));
        var area = new OmbRectangle(0, 40, 10, 10);

        ((Action)(() => builder.AddDisplay(new OmbRectangle(-1, 40, 10, 10)))).Should().Throw<ArgumentException>();
        ((Action)(() => builder.AddDisplay(new OmbRectangle(0, 40, 0, 10)))).Should().Throw<ArgumentException>();
        ((Action)(() => builder.AddDisplay(area, new OmbSize(0, 1)))).Should().Throw<ArgumentException>();
        ((Action)(() => builder.AddButton(area, foreignDisplay))).Should().Throw<ArgumentException>();
        ((Action)(() => builder.AddDial(area, 0))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => builder.AddDial(area, 30, foreignButton))).Should().Throw<ArgumentException>();
        ((Action)(() => builder.AddTouchSurface(area, new OmbSize(0, 0)))).Should().Throw<ArgumentException>();
        ((Action)(() => builder.AddTouchSurface(area, new OmbSize(10, 10), foreignDisplay))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void BoardThatOnlyImplementsKeysGetsTheRestFromTheInterface()
    {
        var keys = new GridKeyLayout(3, 2, 16, 4);
        using var fake = new FakeMacroBoard(keys);
        IMacroBoard board = fake;

        board.Displays.Should().HaveCount(6);
        board.Buttons.Should().HaveCount(6);
        board.Buttons[4].Display.Should().BeSameAs(board.Displays[4]);
        board.Displays[4].Area.Should().Be(keys[4]);
        board.Dials.Should().BeEmpty();
        board.TouchSurfaces.Should().BeEmpty();

        // The same objects every time.
        board.Displays.Should().BeSameAs(board.Displays);
    }

    [Fact]
    public void BoardThatOnlyImplementsKeysReportsItsKeysAsButtons()
    {
        using var fake = new FakeMacroBoard(new GridKeyLayout(3, 2, 16, 4));
        IMacroBoard board = fake;

        var events = new List<string>();
        object sender = null;

        void OnButton(object s, ButtonEventArgs e)
        {
            sender = s;
            events.Add($"{e.Button} {e.IsDown}");
        }

        board.ButtonStateChanged += OnButton;

        // These can never happen on such a board; subscribing must just do nothing.
        board.DialRotated += (_, _) => events.Add("dial");
        board.Touched += (_, _) => events.Add("touch");

        fake.TriggerKeyEvent(3, true);
        fake.TriggerKeyEvent(3, false);

        board.ButtonStateChanged -= OnButton;
        fake.TriggerKeyEvent(1, true);

        events.Should().Equal("3 True", "3 False");
        sender.Should().BeSameAs(fake);
    }

    [Fact]
    public void BoardThatOnlyImplementsKeysDrawsDisplaysAsKeys()
    {
        var keys = new GridKeyLayout(3, 2, 16, 4);
        using var fake = new FakeMacroBoard(keys);
        using var reference = new FakeMacroBoard(keys);
        IMacroBoard board = fake;

        board.SetDisplayBitmap(4, Red);
        reference.SetKeyBitmap(4, Red);

        GetPixels(fake.BoardImage).Should().Equal(GetPixels(reference.BoardImage));

        ((Action)(() => board.SetDisplayBitmap(6, Red))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => board.SetDisplayBitmap(-1, Red))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void InMemoryBoardRemembersTheImagesOfAllDisplays()
    {
        using var board = new InMemoryMacroBoard(CreateLayoutWithEverything());
        var displayChanges = new List<int>();
        var keyChanges = new List<int>();
        board.DisplayBitmapChanged += (_, e) => displayChanges.Add(e.Display);
        board.KeyBitmapChanged += (_, e) => keyChanges.Add(e.Key);

        board.SetDisplayBitmap(6, Red);
        board.SetDisplayBitmap(2, Green);

        board.GetDisplayBitmap(6).Should().BeSameAs(Red);
        board.GetDisplayBitmap(7).Should().BeSameAs(KeyBitmap.Black);

        // A key is a display with the same number.
        board.GetKeyBitmap(2).Should().BeSameAs(Green);
        board.GetDisplayBitmap(2).Should().BeSameAs(Green);

        displayChanges.Should().Contain([6, 2]);
        keyChanges.Should().Contain(2).And.NotContain(6);

        ((Action)(() => board.SetDisplayBitmap(8, Red))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => board.SetKeyBitmap(6, Red))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => board.GetKeyBitmap(6))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void InMemoryBoardRaisesButtonEventsAndKeyEventsOnlyForKeys()
    {
        using var board = new InMemoryMacroBoard(CreateLayoutWithEverything());
        var events = Record(board);

        board.SetButtonState(1, true);
        board.SetButtonState(1, true);
        board.SetKeyState(1, false);
        board.SetButtonState(6, true);

        board.IsButtonDown(6).Should().BeTrue();
        board.IsButtonDown(1).Should().BeFalse();

        board.SetButtonState(6, false);

        events.Where(e => e.StartsWith("key", StringComparison.Ordinal)).Should().Equal("key 1 True", "key 1 False");

        events.Where(e => e.StartsWith("button", StringComparison.Ordinal)).Should().Equal(
            "button 1 True",
            "button 1 False",
            "button 6 True",
            "button 6 False"
        );

        ((Action)(() => board.SetButtonState(8, true))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => board.SetKeyState(6, true))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void InMemoryBoardRaisesDialEventsWithStepsAndTurns()
    {
        using var board = new InMemoryMacroBoard(CreateLayoutWithEverything());
        var events = new List<DialEventArgs>();
        board.DialRotated += (_, e) => events.Add(e);

        board.RotateDial(0, 15);
        board.RotateDial(1, -6);
        board.RotateDial(1, 0);

        events.Should().HaveCount(2);
        events[0].Should().BeEquivalentTo(new { Dial = 0, Steps = 15, Turns = 0.5 });
        events[1].Should().BeEquivalentTo(new { Dial = 1, Steps = -6, Turns = -0.25 });

        ((Action)(() => board.RotateDial(2, 1))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void InMemoryBoardRaisesTouchEvents()
    {
        using var board = new InMemoryMacroBoard(CreateLayoutWithEverything());
        var events = Record(board);

        board.Touch(0, TouchGesture.Tap, new OmbPoint(10, 20));
        board.Touch(0, TouchGesture.LongPress, new OmbPoint(559, 99));
        board.Touch(0, TouchGesture.Flick, new OmbPoint(10, 20), new OmbPoint(300, 25));

        events.Should().Equal(
            "touch 0 Tap 10,20 10,20",
            "touch 0 LongPress 559,99 559,99",
            "touch 0 Flick 10,20 300,25"
        );

        // Positions are within the size of the touch surface.
        ((Action)(() => board.Touch(0, TouchGesture.Tap, new OmbPoint(560, 0)))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => board.Touch(0, TouchGesture.Flick, new OmbPoint(0, 0), new OmbPoint(0, 100)))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => board.Touch(1, TouchGesture.Tap, new OmbPoint(0, 0)))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void DisconnectedInMemoryBoardRaisesNoInputEvents()
    {
        using var board = new InMemoryMacroBoard(CreateLayoutWithEverything());
        var events = Record(board);

        board.IsConnected = false;
        events.Clear();

        board.SetButtonState(6, true);
        board.RotateDial(0, 3);
        board.Touch(0, TouchGesture.Tap, new OmbPoint(1, 1));

        events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("press effect")]
    [InlineData("disconnect replay")]
    [InlineData("both")]
    public void AdaptersPassEverythingThrough(string kind)
    {
        using var inner = new InMemoryMacroBoard(CreateLayoutWithEverything());

        using var board = kind switch
        {
            "press effect" => inner.WithButtonPressEffect(),
            "disconnect replay" => inner.WithDisconnectReplay(),
            _ => inner.WithButtonPressEffect().WithDisconnectReplay(),
        };

        board.Displays.Should().BeSameAs(inner.Displays);
        board.Buttons.Should().BeSameAs(inner.Buttons);
        board.Dials.Should().BeSameAs(inner.Dials);
        board.TouchSurfaces.Should().BeSameAs(inner.TouchSurfaces);

        var events = Record(board);

        inner.SetButtonState(6, true);
        inner.RotateDial(1, 2);
        inner.Touch(0, TouchGesture.Tap, new OmbPoint(5, 6));

        events.Should().Equal("button 6 True", "dial 1 2", "touch 0 Tap 5,6 5,6");

        board.SetDisplayBitmap(6, Red);
        inner.GetDisplayBitmap(6).Should().BeSameAs(Red);
    }

    [Fact]
    public void DisplayOfAKeyGoesThroughAnAdapterLikeTheKey()
    {
        // The press effect changes the image of a key that is held down. That must also
        // work for an image that was set as "display" instead of "key".
        using var inner = new InMemoryMacroBoard(CreateLayoutWithEverything());
        using var viaKey = new InMemoryMacroBoard(CreateLayoutWithEverything());
        using var board = inner.WithButtonPressEffect();
        using var keyBoard = viaKey.WithButtonPressEffect();

        inner.SetKeyState(2, true);
        viaKey.SetKeyState(2, true);

        board.SetDisplayBitmap(2, Red);
        keyBoard.SetKeyBitmap(2, Red);

        GetPixels(inner.GetKeyBitmap(2)).Should().Equal(GetPixels(viaKey.GetKeyBitmap(2)));
    }

    [Fact]
    public void DisconnectReplayAlsoRestoresDisplaysThatAreNoKeys()
    {
        using var inner = new InMemoryMacroBoard(CreateLayoutWithEverything());
        using var board = inner.WithDisconnectReplay();

        board.SetKeyBitmap(1, Green);
        board.SetDisplayBitmap(6, Red);
        board.SetDisplayBitmap(3, Red);

        // An in-memory board forgets everything when it is disconnected, like a device.
        inner.IsConnected = false;
        inner.IsConnected = true;

        inner.GetDisplayBitmap(6).Should().BeSameAs(Red);
        inner.GetKeyBitmap(1).Should().BeSameAs(Green);
        inner.GetKeyBitmap(3).Should().BeSameAs(Red);
        inner.GetDisplayBitmap(7).Should().BeSameAs(KeyBitmap.Black);
    }

    [Fact]
    public void FullScreenImageCoversAllDisplays()
    {
        using var board = new InMemoryMacroBoard(CreateLayoutWithEverything());

        // The displays together are 56 x 60 (the dials below them show nothing). Red above,
        // green below: the keys (y below 36) are red, the strip (y from 40 to 50) and the
        // light of the sensor (y from 50 to 60) green.
        var pixels = new byte[56 * 60 * 3];

        for (var y = 0; y < 60; y++)
        {
            for (var x = 0; x < 56; x++)
            {
                pixels[(((y * 56) + x) * 3) + (y < 38 ? 2 : 1)] = 255;
            }
        }

        board.DrawFullScreenBitmap(KeyBitmap.Create.FromBgr24Array(56, 60, pixels));

        for (var keyId = 0; keyId < 6; keyId++)
        {
            GetPixels(board.GetKeyBitmap(keyId)).Take(3).Should().Equal(0, 0, 255);
        }

        var strip = board.GetDisplayBitmap(6);
        strip.Width.Should().Be(56);
        strip.Height.Should().Be(10);
        GetPixels(strip).Take(3).Should().Equal(0, 255, 0);

        GetPixels(board.GetDisplayBitmap(7)).Take(3).Should().Equal(0, 255, 0);
    }

    /// <summary>
    /// 3x2 keys of 16 pixels with a gap of 4 (56 x 36), below them a touch strip with a
    /// display, a touch sensor with a light, a dial with a button and a dial without one.
    /// </summary>
    private static BoardLayout CreateLayoutWithEverything()
    {
        var builder = new BoardLayoutBuilder(new GridKeyLayout(3, 2, 16, 4));

        var stripArea = new OmbRectangle(0, 40, 56, 10);
        var strip = builder.AddDisplay(stripArea);
        builder.AddTouchSurface(stripArea, new OmbSize(560, 100), strip);

        var sensorArea = new OmbRectangle(0, 50, 10, 10);
        builder.AddButton(sensorArea, builder.AddDisplay(sensorArea, new OmbSize(1, 1)));

        var firstDial = new OmbRectangle(0, 60, 20, 20);
        builder.AddDial(firstDial, 30, builder.AddButton(firstDial));
        builder.AddDial(new OmbRectangle(30, 60, 20, 20), 24);

        return builder.Build();
    }

    private static List<string> Record(IMacroBoard board)
    {
        var events = new List<string>();

        board.KeyStateChanged += (_, e) => events.Add($"key {e.Key} {e.IsDown}");
        board.ButtonStateChanged += (_, e) => events.Add($"button {e.Button} {e.IsDown}");
        board.DialRotated += (_, e) => events.Add($"dial {e.Dial} {e.Steps}");

        board.Touched += (_, e) => events.Add(
            $"touch {e.TouchSurface} {e.Gesture} {e.Position.X},{e.Position.Y} {e.EndPosition.X},{e.EndPosition.Y}"
        );

        return events;
    }

    private static byte[] GetPixels(KeyBitmap bitmap)
    {
        return ((IKeyBitmapDataAccess)bitmap).GetData().ToArray();
    }
}
