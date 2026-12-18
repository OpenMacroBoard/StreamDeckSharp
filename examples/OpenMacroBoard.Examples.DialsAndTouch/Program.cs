using OpenMacroBoard.Examples.CommonStuff;
using OpenMacroBoard.SDK;
using SkiaSharp;
using System;
using System.Linq;
using System.Threading;

namespace OpenMacroBoard.Examples.DialsAndTouch;

/// <summary>
/// A small mixer that uses everything a board can have besides keys: dials set the level of
/// a channel, pushing a dial mutes it, the touch strip shows the levels and sets them where
/// it is touched, an info screen shows what happened last, and the lights of touch sensors
/// change their color. Works with any board; what a board does not have is left out.
/// The virtual board has all of it: start it with <c>--preset plus</c> or <c>--preset neo</c>.
/// </summary>
internal static class Program
{
    private static readonly SKColor[] ChannelColors =
    [
        new(0xFF, 0x5A, 0x4F),
        new(0xFF, 0xB0, 0x2E),
        new(0x3D, 0xDC, 0x84),
        new(0x38, 0xB6, 0xFF),
        new(0xB3, 0x7B, 0xFF),
        new(0xFF, 0x6F, 0xC6),
    ];

    private static readonly Lock Sync = new();

    private static IMacroBoard board;
    private static Channel[] channels = [];
    private static bool[] lightIsOn = [];
    private static string lastEvent = "Turn, push, touch";

    [STAThread]
    private static void Main()
    {
        using var deck = ExampleHelper.OpenBoard();
        board = deck;

        // One channel for each dial. A board without dials gets four, set by touch only.
        var channelCount = Math.Max(board.Dials.Count, board.TouchSurfaces.Count > 0 ? 4 : 0);
        channels = Enumerable.Range(0, channelCount).Select(i => new Channel(30 + (i * 53 % 60))).ToArray();
        lightIsOn = new bool[board.Displays.Count];

        PrintWhatTheBoardHas();

        board.ButtonStateChanged += OnButton;
        board.DialRotated += OnDial;
        board.Touched += OnTouch;

        lock (Sync)
        {
            for (var keyId = 0; keyId < board.Keys.Count; keyId++)
            {
                DrawKey(keyId, false);
            }

            DrawEverythingButKeys();
        }

        ExampleHelper.WaitForKeyToExit();
    }

    private static void PrintWhatTheBoardHas()
    {
        Console.WriteLine($"Keys: {board.Keys.Count}, displays: {board.Displays.Count}, buttons: {board.Buttons.Count}, "
            + $"dials: {board.Dials.Count}, touch surfaces: {board.TouchSurfaces.Count}");
    }

    private static void OnButton(object sender, ButtonEventArgs e)
    {
        lock (Sync)
        {
            var button = board.Buttons[e.Button];
            var dial = board.Dials.FirstOrDefault(d => d.Button == button);

            if (e.Button < board.Keys.Count)
            {
                // A key: the button and the display with the same number.
                Report($"Key {e.Button} {(e.IsDown ? "down" : "up")}");
                DrawKey(e.Button, e.IsDown);
            }
            else if (dial is not null)
            {
                Report($"Dial {dial.Id} {(e.IsDown ? "pushed" : "released")}");

                if (e.IsDown)
                {
                    channels[dial.Id].IsMuted = !channels[dial.Id].IsMuted;
                }
            }
            else
            {
                Report($"Button {e.Button} {(e.IsDown ? "down" : "up")}");

                // For example a touch sensor with a light: the display the button is linked to.
                if (e.IsDown && button.Display is not null)
                {
                    lightIsOn[button.Display.Id] = !lightIsOn[button.Display.Id];
                }
            }

            DrawEverythingButKeys();
        }
    }

    private static void OnDial(object sender, DialEventArgs e)
    {
        lock (Sync)
        {
            // "Turns" is the share of a full turn, whatever the number of steps of the dial
            // is. Here one full turn goes through the whole range.
            var channel = channels[e.Dial];
            channel.Level = Math.Clamp(channel.Level + (e.Turns * 100), 0, 100);

            Report($"Dial {e.Dial}: {e.Steps:+0;-0} -> {channel.Level:0}%");
            DrawEverythingButKeys();
        }
    }

    private static void OnTouch(object sender, TouchEventArgs e)
    {
        lock (Sync)
        {
            var surface = board.TouchSurfaces[e.TouchSurface];

            // Positions are in the range of the touch surface, from 0 to Size - 1.
            var channelId = Math.Min(channels.Length - 1, e.Position.X * channels.Length / surface.Size.Width);
            var channel = channels[channelId];

            switch (e.Gesture)
            {
                case TouchGesture.Tap:
                    var slot = (double)surface.Size.Width / channels.Length;
                    channel.Level = Math.Clamp(((e.Position.X - (channelId * slot)) / slot * 120) - 10, 0, 100);
                    Report($"Tap at {e.Position.X}, {e.Position.Y}: channel {channelId} = {channel.Level:0}%");
                    break;

                case TouchGesture.LongPress:
                    channel.IsMuted = !channel.IsMuted;
                    Report($"Long press at {e.Position.X}, {e.Position.Y}: channel {channelId} {(channel.IsMuted ? "muted" : "on")}");
                    break;

                case TouchGesture.Flick:
                    var change = (e.EndPosition.X - e.Position.X) * 100.0 / surface.Size.Width;

                    foreach (var each in channels)
                    {
                        each.Level = Math.Clamp(each.Level + change, 0, 100);
                    }

                    Report($"Flick from {e.Position.X} to {e.EndPosition.X}: all channels {change:+0;-0}%");
                    break;
            }

            DrawEverythingButKeys();
        }
    }

    private static void Report(string text)
    {
        lastEvent = text;
        Console.WriteLine(text);
    }

    private static void DrawKey(int keyId, bool isDown)
    {
        var size = board.Displays[keyId].Size;
        using var font = ExampleFonts.Create(size.Height * 0.4f, true);
        using var paint = new SKPaint { IsAntialias = true };

        var bitmap = KeyBitmap.Create.FromSkiaCanvas(size.Width, size.Height, canvas =>
        {
            canvas.Clear(isDown ? new SKColor(0xFF, 0xFF, 0xFF) : new SKColor(0x20, 0x24, 0x2C));
            paint.Color = isDown ? SKColors.Black : new SKColor(0x8A, 0x93, 0xA6);
            canvas.DrawText($"{keyId}", size.Width / 2f, size.Height * 0.64f, SKTextAlign.Center, font, paint);
        });

        board.SetKeyBitmap(keyId, bitmap);
    }

    private static void DrawEverythingButKeys()
    {
        // The displays after the keys: strips, info screens, lights.
        foreach (var display in board.Displays.Skip(board.Keys.Count))
        {
            if (display.Size is { Width: 1, Height: 1 })
            {
                // A light shows one color.
                var color = lightIsOn[display.Id] ? ChannelColors[display.Id % ChannelColors.Length] : new SKColor(0x30, 0x30, 0x30);
                board.SetDisplayBitmap(display.Id, KeyBitmap.Create.FromRgb(color.Red, color.Green, color.Blue));
            }
            else if (board.TouchSurfaces.Any(surface => surface.Display == display))
            {
                board.SetDisplayBitmap(display.Id, DrawMixer(display.Size));
            }
            else
            {
                board.SetDisplayBitmap(display.Id, DrawInfo(display.Size));
            }
        }
    }

    private static KeyBitmap DrawMixer(OmbSize size)
    {
        using var font = ExampleFonts.Create(size.Height * 0.22f, true);
        using var paint = new SKPaint { IsAntialias = true };

        return KeyBitmap.Create.FromSkiaCanvas(size.Width, size.Height, canvas =>
        {
            canvas.Clear(new SKColor(0x12, 0x14, 0x1A));

            var slot = (float)size.Width / channels.Length;
            var margin = slot * 0.08f;

            for (var i = 0; i < channels.Length; i++)
            {
                var channel = channels[i];
                var left = (i * slot) + margin;
                var width = slot - (2 * margin);
                var top = size.Height * 0.52f;
                var height = size.Height * 0.30f;
                var color = channel.IsMuted ? new SKColor(0x55, 0x58, 0x60) : ChannelColors[i % ChannelColors.Length];

                paint.Color = new SKColor(0x2B, 0x2F, 0x3A);
                canvas.DrawRoundRect(SKRect.Create(left, top, width, height), height / 2, height / 2, paint);

                paint.Color = color;
                var filled = Math.Max(height, width * (float)(channel.Level / 100));
                canvas.DrawRoundRect(SKRect.Create(left, top, filled, height), height / 2, height / 2, paint);

                var text = channel.IsMuted ? "muted" : $"{channel.Level:0}%";
                canvas.DrawText($"CH {i + 1}", left, size.Height * 0.36f, SKTextAlign.Left, font, paint);

                paint.Color = SKColors.White;
                canvas.DrawText(text, left + width, size.Height * 0.36f, SKTextAlign.Right, font, paint);
            }
        });
    }

    private static KeyBitmap DrawInfo(OmbSize size)
    {
        using var font = ExampleFonts.Create(size.Height * 0.30f, true);
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White };

        return KeyBitmap.Create.FromSkiaCanvas(size.Width, size.Height, canvas =>
        {
            canvas.Clear(new SKColor(0x12, 0x14, 0x1A));
            canvas.DrawText(lastEvent, size.Width / 2f, size.Height * 0.62f, SKTextAlign.Center, font, paint);
        });
    }

    private sealed class Channel(double level)
    {
        public double Level { get; set; } = level;
        public bool IsMuted { get; set; }
    }
}
