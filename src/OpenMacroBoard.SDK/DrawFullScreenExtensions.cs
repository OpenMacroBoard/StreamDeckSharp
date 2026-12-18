using System;
using System.Linq;

namespace OpenMacroBoard.SDK;

/// <summary>
/// Extension method to generate "full screen" images.
/// </summary>
public static class DrawFullScreenExtensions
{
    /// <summary>
    /// Draw a given image as full screen (spanning over all displays of the board).
    /// </summary>
    /// <remarks>
    /// <para>
    /// On a board that only has keys the image spans the keys. On a board with more displays
    /// (for example a touch strip) it spans those too.
    /// </para>
    /// </remarks>
    /// <param name="board">The board the image should be drawn to.</param>
    /// <param name="bitmap">The image that should be drawn.</param>
    /// <param name="resizeMode">How the image is fitted into the area of all displays.</param>
    public static void DrawFullScreenBitmap
    (
        this IMacroBoard board,
        KeyBitmap bitmap,
        OmbResizeMode resizeMode = OmbResizeMode.BoxPad
    )
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(bitmap);

        var displays = board.Displays;
        var right = 0;
        var bottom = 0;

        foreach (var area in displays.Select(display => display.Area))
        {
            right = Math.Max(right, area.Right);
            bottom = Math.Max(bottom, area.Bottom);
        }

        var fullSize = new OmbSize(right, bottom);
        var fullImage = bitmap.Resize(fullSize.Width, fullSize.Height, resizeMode);
        var fullImageData = ((IKeyBitmapDataAccess)fullImage).GetData().Span;

        foreach (var display in displays)
        {
            var img = GetKeyImageFromFull(display.Area, fullImageData, fullSize);
            board.SetDisplayBitmap(display.Id, img);
        }
    }

    private static KeyBitmap GetKeyImageFromFull
    (
        OmbRectangle keyPos,
        ReadOnlySpan<byte> fullImageData,
        OmbSize fullImageSize
    )
    {
        var keyImgData = new byte[keyPos.Width * keyPos.Height * 3];
        var stride = 3 * fullImageSize.Width;

        for (var y = 0; y < keyPos.Height; y++)
        {
            var row = fullImageData.Slice(((keyPos.Top + y) * stride) + (keyPos.Left * 3), keyPos.Width * 3);
            row.CopyTo(keyImgData.AsSpan(y * keyPos.Width * 3));
        }

        return new KeyBitmap(keyPos.Width, keyPos.Height, keyImgData);
    }
}
