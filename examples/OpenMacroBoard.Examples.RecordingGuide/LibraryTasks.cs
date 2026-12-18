using OpenMacroBoard.SDK;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// The tasks of a run in which this library drives the device.
/// </summary>
internal static class LibraryTasks
{
    private static readonly (string Name, SKColor Color)[] Colors =
    [
        ("red", SKColors.Red),
        ("green", SKColors.Lime),
        ("blue", SKColors.Blue),
    ];

    public static IReadOnlyList<GuideTask> Create()
    {
        return
        [
            new(1, "Read firmware version and serial number", null, ReadInformation),
            new(2, "Brightness", null, ChangeBrightness),
            new(3, "Key colors (order of red, green, blue)", b => b.Keys.Count >= 3, DrawKeyColors),
            new(4, "Key numbers (which key is which)", null, DrawKeyNumbers),
            new(5, "Key orientation (turned or mirrored)", b => b.Keys.Count >= 4, DrawKeyOrientation),
            new(6, "Key image edges", b => b.Keys.CountY >= 2, DrawKeyFrame),
            new(7, "Other screens (touch strip, info screen)", b => OtherScreens(b).Any(), DrawOtherScreens),
            new(8, "Lights", b => Lights(b).Any(), SetLights),
            new(9, "Logo", null, ShowLogo),
            new(10, "Press every key", null, PressKeys),
            new(11, "Two keys at once", b => b.Keys.Count >= 2, PressTwoKeys),
            new(12, "Buttons that are no keys", b => OtherButtons(b).Any(), PressOtherButtons),
            new(13, "Dials: one click each way, push", b => b.Dials.Count > 0, TurnDials),
            new(14, "Dials: full turn, fast turn, turn while pushed", b => b.Dials.Count > 0, TurnDialFar),
            new(15, "Touch: tap, long press, swipe", b => b.TouchSurfaces.Count > 0, Touch),
            new(16, "Touch: slow movement", b => b.TouchSurfaces.Count > 0, TouchSlowly),
            new(17, "Unplug and plug in again", null, Reconnect),
        ];
    }

    private static IEnumerable<DisplayInfo> OtherScreens(IMacroBoard board)
    {
        return board.Displays.Skip(board.Keys.Count).Where(d => d.Size is not { Width: 1, Height: 1 });
    }

    private static IEnumerable<DisplayInfo> Lights(IMacroBoard board)
    {
        return board.Displays.Skip(board.Keys.Count).Where(d => d.Size is { Width: 1, Height: 1 });
    }

    private static IEnumerable<ButtonInfo> OtherButtons(IMacroBoard board)
    {
        return board.Buttons.Skip(board.Keys.Count).Where(button => !board.Dials.Any(d => d.Button == button));
    }

    private static void ClearKeys(Guide guide)
    {
        guide.Board.ClearKeys();
        guide.Sent("all keys black");
    }

    private static void ReadInformation(Guide guide)
    {
        guide.Say("Reading firmware version and serial number ...");

        guide.Log.Write("result", ("firmware", Try(guide.Board.GetFirmwareVersion)));
        guide.Log.Write("result", ("serial", Try(guide.Board.GetSerialNumber)));
    }

    private static string Try(Func<string> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return $"FAILED {ex.GetType().Name}: {ex.Message}";
        }
    }

    private static void ChangeBrightness(Guide guide)
    {
        guide.Say("Watch the device: it gets dark and bright again ...");
        guide.Board.DrawFullScreenBitmap(TestImages.Solid(SKColors.White), OmbResizeMode.Stretch);
        guide.Sent("all displays white");

        foreach (var percent in new[] { 100, 10, 100 })
        {
            guide.Pause();
            guide.Board.SetBrightness((byte)percent);
            guide.Sent("brightness", ("percent", percent));
        }

        guide.AskYesNo("brightness-changed", "Did the device get dark and bright again?");
        ClearKeys(guide);
    }

    private static void DrawKeyColors(Guide guide)
    {
        ClearKeys(guide);

        // Twice, with the colors on other keys: one answer could be a slip of the finger.
        for (var round = 0; round < 2; round++)
        {
            var order = Colors.OrderBy(_ => guide.Random.Next()).ToArray();

            for (var keyId = 0; keyId < 3; keyId++)
            {
                guide.Board.SetKeyBitmap(keyId, TestImages.Solid(order[keyId].Color));
                guide.Sent("key color", ("key", keyId), ("color", order[keyId].Name));
            }

            foreach (var wanted in new[] { "red", "blue" })
            {
                var expected = Array.FindIndex(order, c => c.Name == wanted);
                var pressed = guide.PickKey($"color-{wanted}-{round}", $"Three keys show plain colors. Press the {wanted.ToUpperInvariant()} one.");
                guide.Log.Write("result", ("check", $"key that was sent {wanted}"), ("expectedKey", expected), ("pressedKey", pressed), ("matches", expected == pressed));
            }
        }

        ClearKeys(guide);
    }

    private static void DrawKeyNumbers(Guide guide)
    {
        var count = guide.Board.Keys.Count;

        for (var keyId = 0; keyId < count; keyId++)
        {
            var size = guide.Board.Displays[keyId].Size;
            guide.Board.SetKeyBitmap(keyId, TestImages.Label(size, keyId.ToString(CultureInfo.InvariantCulture), new SKColor(0x20, 0x24, 0x2C)));
            guide.Sent("key number", ("key", keyId));
        }

        guide.Say("Every key shows a number.");

        // The first, the last and one in between.
        foreach (var wanted in new[] { 0, count - 1, 1 + guide.Random.Next(Math.Max(1, count - 2)) }.Distinct())
        {
            var pressed = guide.PickKey($"number-{wanted}", $"Press the key that shows the number {wanted}.");
            guide.Log.Write("result", ("check", $"key that was sent the number {wanted}"), ("expectedKey", wanted), ("pressedKey", pressed), ("matches", wanted == pressed));
        }

        guide.AskYesNo("numbers-in-order", "Do the numbers count 0, 1, 2 ... from the top left, row by row?");
        ClearKeys(guide);
    }

    private static void DrawKeyOrientation(Guide guide)
    {
        const string text = "FR7";

        var variants = new List<(string Name, Func<KeyBitmap, KeyBitmap> Turn)>
        {
            ("upright", b => b),
            ("rotated 180", b => b.Rotate180()),
            ("mirrored left-right", b => b.FlipHorizontal()),
            ("mirrored top-bottom", b => b.FlipVertical()),
        };

        if (guide.Board.Keys.Count >= 6)
        {
            variants.Add(("rotated 90 clockwise", b => b.Rotate90()));
            variants.Add(("rotated 90 counterclockwise", b => b.Rotate270()));
        }

        ClearKeys(guide);

        for (var round = 0; round < 2; round++)
        {
            var order = variants.OrderBy(_ => guide.Random.Next()).ToArray();

            for (var keyId = 0; keyId < order.Length; keyId++)
            {
                var upright = TestImages.Label(guide.Board.Displays[keyId].Size, text, new SKColor(0x20, 0x24, 0x2C));
                guide.Board.SetKeyBitmap(keyId, order[keyId].Turn(upright));
                guide.Sent("key orientation", ("key", keyId), ("sentAs", order[keyId].Name));
            }

            var pressed = guide.PickKey($"orientation-{round}", $"Several keys show \"{text}\", most of them turned or mirrored. Press the one that reads normally.");
            var seenAsUpright = pressed >= 0 && pressed < order.Length ? order[pressed].Name : "none";

            // "upright" is what is expected. Anything else tells how the device turns images.
            guide.Log.Write("result", ("check", "variant that looks upright on the device"), ("pressedKey", pressed), ("sentAs", seenAsUpright));
        }

        ClearKeys(guide);
    }

    private static void DrawKeyFrame(Guide guide)
    {
        ClearKeys(guide);

        // Top left and top right: the answers are shown in the last row.
        foreach (var keyId in new[] { 0, guide.Board.Keys.CountX - 1 }.Distinct())
        {
            guide.Board.SetKeyBitmap(keyId, TestImages.Orientation(guide.Board.Displays[keyId].Size, "F"));
            guide.Sent("key frame image", ("key", keyId));
        }

        guide.AskYesNo("frame-complete", "The top left and top right key show a white frame. Is it complete on all four sides of both?");
        guide.Ask("frame-red-corner", "In which corner of those keys is the RED square?", "top left", "top right", "bottom left", "bottom right");
        ClearKeys(guide);
    }

    private static void DrawOtherScreens(Guide guide)
    {
        foreach (var display in OtherScreens(guide.Board))
        {
            guide.Board.SetDisplayBitmap(display.Id, TestImages.Orientation(display.Size, $"SCREEN {display.Id}"));
            guide.Sent("screen image", ("display", display.Id), ("width", display.Size.Width), ("height", display.Size.Height));

            guide.Ask(
                $"screen-{display.Id}-look",
                $"A screen that is no key should show \"SCREEN {display.Id}\" in a white frame. How does it look?",
                "correct",
                "upside down",
                "mirrored",
                "nothing"
            );

            guide.AskYesNo($"screen-{display.Id}-frame", "Is the white frame complete on all four sides, with a RED square at the top left?");

            guide.Board.SetDisplayBitmap(display.Id, KeyBitmap.Black);
            guide.Sent("screen black", ("display", display.Id));
        }
    }

    private static void SetLights(Guide guide)
    {
        var number = 0;

        foreach (var lightId in Lights(guide.Board).Select(light => light.Id))
        {
            number++;

            for (var round = 0; round < 2; round++)
            {
                var (name, color) = Colors[guide.Random.Next(Colors.Length)];

                guide.Board.SetDisplayBitmap(lightId, TestImages.Solid(color));
                guide.Sent("light color", ("display", lightId), ("color", name));

                var seen = guide.Ask($"light-{lightId}-{round}", $"Light {number} (counted from the left) was set to a color. Which one does it show?", "red", "green", "blue", "nothing");
                guide.Log.Write("result", ("check", "color of the light"), ("sent", name), ("seen", seen), ("matches", name == seen));
            }

            guide.Board.SetDisplayBitmap(lightId, KeyBitmap.Black);
            guide.Sent("light off", ("display", lightId));
        }
    }

    private static void ShowLogo(Guide guide)
    {
        guide.Say("Watch the device: it shows its logo for a moment ...");
        guide.Board.ShowLogo();
        guide.Sent("logo");
        guide.Pause();
        guide.Pause();

        guide.AskYesNo("logo-seen", "Did the device show its logo (before the answers appeared)?");
    }

    private static void PressKeys(Guide guide)
    {
        var keys = guide.Board.Keys;

        for (var keyId = 0; keyId < keys.Count; keyId++)
        {
            var row = (keyId / keys.CountX) + 1;
            var column = (keyId % keys.CountX) + 1;

            // The key to press lights up, so nobody has to count.
            guide.Board.SetKeyBitmap(keyId, TestImages.Solid(SKColors.White));
            guide.Sent("key white", ("key", keyId));

            guide.Expect($"Press and release the WHITE key (row {row}, column {column}).", $"key {keyId} down", $"key {keyId} up");

            guide.Board.SetKeyBitmap(keyId, KeyBitmap.Black);
            guide.Sent("key black", ("key", keyId));
        }
    }

    private static void PressTwoKeys(Guide guide)
    {
        guide.Expect(
            "Hold the first key (top left), press and release the second key (right of it), release the first key.",
            "key 0 down",
            "key 1 down",
            "key 1 up",
            "key 0 up"
        );
    }

    private static void PressOtherButtons(Guide guide)
    {
        var number = 0;

        foreach (var buttonId in OtherButtons(guide.Board).Select(b => b.Id))
        {
            number++;
            guide.Expect($"Touch and release button {number} that is no key (counted from the left).", $"button {buttonId} down", $"button {buttonId} up");
        }
    }

    private static void TurnDials(Guide guide)
    {
        foreach (var dial in guide.Board.Dials)
        {
            var name = $"dial {dial.Id + 1} (from the left)";

            guide.Expect($"Turn {name} ONE click clockwise.", $"dial {dial.Id} steps 1");
            guide.Expect($"Turn {name} ONE click counterclockwise.", $"dial {dial.Id} steps -1");

            if (dial.Button is not null)
            {
                guide.Expect($"Push and release {name}.", $"button {dial.Button.Id} down", $"button {dial.Button.Id} up");
            }
        }
    }

    private static void TurnDialFar(Guide guide)
    {
        var fullTurn = guide.CountDialSteps("Turn dial 1 slowly exactly ONE FULL turn clockwise (watch a mark on it).", 0);
        guide.Log.Write("result", ("check", "steps of one full turn"), ("steps", fullTurn), ("assumed", guide.Board.Dials[0].StepsPerTurn));

        var fast = guide.CountDialSteps("Spin dial 1 fast clockwise for a moment.", 0);
        guide.Log.Write("result", ("check", "steps of a fast spin"), ("steps", fast));

        var pushed = guide.CountDialSteps("Hold dial 1 pushed, turn it a few clicks clockwise, release it.", 0);
        guide.Log.Write("result", ("check", "steps while pushed"), ("steps", pushed));
    }

    private static void Touch(Guide guide)
    {
        foreach (var surfaceId in guide.Board.TouchSurfaces.Select(s => s.Id))
        {
            var steps = new (string Instruction, string Gesture)[]
            {
                ("Tap the touch strip at its LEFT end.", "Tap"),
                ("Tap the touch strip at its RIGHT end.", "Tap"),
                ("Tap the touch strip in the middle, at its TOP edge.", "Tap"),
                ("Tap the touch strip in the middle, at its BOTTOM edge.", "Tap"),
                ("Touch the middle of the touch strip and hold for two seconds.", "LongPress"),
                ("Swipe over the touch strip from left to right.", "Flick"),
                ("Swipe over the touch strip from right to left.", "Flick"),
            };

            foreach (var (instruction, gesture) in steps)
            {
                guide.Expect(instruction, $"touch {surfaceId} {gesture}*");
            }
        }
    }

    private static void TouchSlowly(Guide guide)
    {
        guide.Do("Move a finger slowly over the touch strip from left to right for three seconds, then lift it.");
        guide.Do("Put two fingers on the touch strip at once, then lift them.");
    }

    private static void Reconnect(Guide guide)
    {
        if (!guide.Expect("Unplug the device, wait three seconds, plug it in again (same port).", "connected False", "connected True"))
        {
            return;
        }

        guide.Pause();
        guide.Board.SetKeyBitmap(0, TestImages.Solid(SKColors.Lime));
        guide.Sent("key color", ("key", 0), ("color", "green"));

        guide.AskYesNo("works-after-reconnect", "Is the top left key green now?");
        ClearKeys(guide);
    }
}
