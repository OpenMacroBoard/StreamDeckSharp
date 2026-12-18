using OpenMacroBoard.Examples.CommonStuff;
using OpenMacroBoard.SDK;
using SkiaSharp;
using System;
using System.IO;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// The images the guide shows, and the files it writes for the run with the Elgato software.
/// </summary>
internal static class TestImages
{
    /// <summary>
    /// An image that shows how it is turned or mirrored: a white frame, a red corner at the
    /// top left, a green one at the top right, a blue one at the bottom left, text in the middle.
    /// </summary>
    public static KeyBitmap Orientation(OmbSize size, string text)
    {
        return KeyBitmap.Create.FromSkiaCanvas(size.Width, size.Height, canvas => DrawOrientation(canvas, size, text));
    }

    /// <summary>
    /// A label on a colored background, for answers and for keys to choose from.
    /// </summary>
    public static KeyBitmap Label(OmbSize size, string text, SKColor background)
    {
        return KeyBitmap.Create.FromSkiaCanvas(size.Width, size.Height, canvas => DrawLabel(canvas, size, text, background));
    }

    public static KeyBitmap Solid(SKColor color)
    {
        return KeyBitmap.Create.FromRgb(color.Red, color.Green, color.Blue);
    }

    /// <summary>
    /// Writes the image files to use as icons and backgrounds in the Elgato software.
    /// </summary>
    public static void WriteFiles(string folder)
    {
        Directory.CreateDirectory(folder);

        var key = new OmbSize(144, 144);
        Save(Path.Combine(folder, "key-orientation.png"), key, canvas => DrawOrientation(canvas, key, "F"));
        Save(Path.Combine(folder, "key-red.png"), key, canvas => canvas.Clear(SKColors.Red));
        Save(Path.Combine(folder, "key-green.png"), key, canvas => canvas.Clear(SKColors.Lime));
        Save(Path.Combine(folder, "key-blue.png"), key, canvas => canvas.Clear(SKColors.Blue));

        foreach (var (name, width, height) in new[] { ("strip-800x100", 800, 100), ("strip-1200x100", 1200, 100), ("info-248x58", 248, 58) })
        {
            var size = new OmbSize(width, height);
            Save(Path.Combine(folder, name + ".png"), size, canvas => DrawOrientation(canvas, size, "STRIP"));
        }
    }

    private static void Save(string file, OmbSize size, Action<SKCanvas> draw)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));

        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Black);
            draw(canvas);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(file, data.ToArray());
    }

    private static void DrawOrientation(SKCanvas canvas, OmbSize size, string text)
    {
        var corner = Math.Max(4, Math.Min(size.Width, size.Height) / 4);

        using var font = ExampleFonts.Create(Math.Min(size.Height * 0.5f, size.Width * 1.2f / Math.Max(2, text.Length)), true);
        using var paint = new SKPaint { IsAntialias = false };

        paint.Color = SKColors.White;
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 2;
        canvas.DrawRect(SKRect.Create(1, 1, size.Width - 2, size.Height - 2), paint);

        paint.Style = SKPaintStyle.Fill;
        paint.Color = SKColors.Red;
        canvas.DrawRect(SKRect.Create(0, 0, corner, corner), paint);
        paint.Color = SKColors.Lime;
        canvas.DrawRect(SKRect.Create(size.Width - corner, 0, corner, corner), paint);
        paint.Color = SKColors.Blue;
        canvas.DrawRect(SKRect.Create(0, size.Height - corner, corner, corner), paint);

        paint.Color = SKColors.White;
        paint.IsAntialias = true;
        canvas.DrawText(text, size.Width / 2f, (size.Height / 2f) + (font.Size * 0.35f), SKTextAlign.Center, font, paint);
    }

    private static void DrawLabel(SKCanvas canvas, OmbSize size, string text, SKColor background)
    {
        using var font = ExampleFonts.Create(Math.Min(size.Height * 0.42f, size.Width * 1.5f / Math.Max(2, text.Length)), true);
        using var paint = new SKPaint { IsAntialias = true };

        canvas.Clear(background);

        // Dark text on light colors, light text on dark ones.
        var isLight = (background.Red * 3) + (background.Green * 6) + background.Blue > 1400;
        paint.Color = isLight ? SKColors.Black : SKColors.White;
        canvas.DrawText(text, size.Width / 2f, (size.Height / 2f) + (font.Size * 0.35f), SKTextAlign.Center, font, paint);
    }
}
