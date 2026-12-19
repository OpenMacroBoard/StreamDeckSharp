using OpenMacroBoard.SDK;
using System;
using System.Linq;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// A small image the probe draws on: plain colors, frames, lines and texts, without smoothing,
/// so a person can tell exactly where an edge is.
/// </summary>
internal sealed class Canvas
{
    private readonly byte[] pixels;

    public Canvas(int width, int height)
    {
        Width = width;
        Height = height;
        pixels = new byte[width * height * 3];
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>
    /// A key that shows one color.
    /// </summary>
    public static Canvas Solid(int size, Rgb color)
    {
        return new Canvas(size, size).Fill(color);
    }

    /// <summary>
    /// A key that shows a text on a color. The text has one line for each "\n" in it.
    /// </summary>
    public static Canvas Label(int size, string text, Rgb background)
    {
        return new Canvas(size, size).Fill(background).Text(text, Rgb.White);
    }

    public Canvas Fill(Rgb color)
    {
        return FillRect(0, 0, Width, Height, color);
    }

    public Canvas FillRect(int left, int top, int width, int height, Rgb color)
    {
        for (var y = Math.Max(0, top); y < Math.Min(Height, top + height); y++)
        {
            for (var x = Math.Max(0, left); x < Math.Min(Width, left + width); x++)
            {
                Set(x, y, color);
            }
        }

        return this;
    }

    /// <summary>
    /// Draws the outermost pixels of the image.
    /// </summary>
    public Canvas Frame(int thickness, Rgb color)
    {
        FillRect(0, 0, Width, thickness, color);
        FillRect(0, Height - thickness, Width, thickness, color);
        FillRect(0, 0, thickness, Height, color);
        FillRect(Width - thickness, 0, thickness, Height, color);

        return this;
    }

    /// <summary>
    /// Draws a line as a row of squares, from one point to another. The points may be outside
    /// of the image.
    /// </summary>
    public Canvas Line(int fromX, int fromY, int toX, int toY, int thickness, Rgb color)
    {
        var steps = Math.Max(Math.Abs(toX - fromX), Math.Abs(toY - fromY));

        for (var step = 0; step <= steps; step++)
        {
            var x = fromX + (int)Math.Round((toX - fromX) * (double)step / Math.Max(1, steps));
            var y = fromY + (int)Math.Round((toY - fromY) * (double)step / Math.Max(1, steps));

            FillRect(x - (thickness / 2), y - (thickness / 2), thickness, thickness, color);
        }

        return this;
    }

    /// <summary>
    /// Draws a text in the middle of the image, as large as it fits.
    /// </summary>
    public Canvas Text(string text, Rgb color)
    {
        var lines = text.Split('\n');
        var longest = lines.Max(l => l.Length);

        if (longest == 0)
        {
            return this;
        }

        // A character is five pixels wide and seven high, with one pixel between characters
        // and two between lines. A twentieth of the image stays free at each side.
        var lineWidth = (longest * (PixelFont.GlyphWidth + 1)) - 1;
        var textHeight = (lines.Length * (PixelFont.GlyphHeight + 2)) - 2;
        var scale = Math.Max(1, Math.Min(Width * 9 / 10 / lineWidth, Height * 9 / 10 / textHeight));
        var top = (Height - (textHeight * scale)) / 2;

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            var line = lines[lineIndex];
            var left = (Width - (((line.Length * (PixelFont.GlyphWidth + 1)) - 1) * scale)) / 2;
            var lineTop = top + (lineIndex * (PixelFont.GlyphHeight + 2) * scale);

            for (var index = 0; index < line.Length; index++)
            {
                DrawCharacter(line[index], left + (index * (PixelFont.GlyphWidth + 1) * scale), lineTop, scale, color);
            }
        }

        return this;
    }

    public KeyBitmap ToBitmap()
    {
        return KeyBitmap.Create.FromBgr24Array(Width, Height, pixels);
    }

    private void DrawCharacter(char character, int left, int top, int scale, Rgb color)
    {
        for (var y = 0; y < PixelFont.GlyphHeight; y++)
        {
            for (var x = 0; x < PixelFont.GlyphWidth; x++)
            {
                if (PixelFont.IsSet(character, x, y))
                {
                    FillRect(left + (x * scale), top + (y * scale), scale, scale, color);
                }
            }
        }
    }

    private void Set(int x, int y, Rgb color)
    {
        var index = ((y * Width) + x) * 3;

        pixels[index] = color.B;
        pixels[index + 1] = color.G;
        pixels[index + 2] = color.R;
    }
}
