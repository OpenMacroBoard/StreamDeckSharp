using OpenMacroBoard.SDK;
using System.Collections.Generic;
using System.Linq;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// One of the eight ways to turn and mirror an image before it is sent, so that the device
/// shows it upright.
/// </summary>
/// <param name="QuarterTurns">How often the image is turned with <see cref="KeyBitmapTransformExtensions.Rotate90"/>.</param>
/// <param name="IsMirrored">Whether the image is mirrored left to right before it is turned.</param>
internal readonly record struct Orientation(int QuarterTurns, bool IsMirrored)
{
    public static IReadOnlyList<Orientation> All { get; } =
    [
        .. from isMirrored in new[] { false, true }
           from turns in Enumerable.Range(0, 4)
           select new Orientation(turns, isMirrored),
    ];

    public KeyBitmap Apply(KeyBitmap upright)
    {
        var bitmap = IsMirrored ? upright.FlipHorizontal() : upright;

        for (var turn = 0; turn < QuarterTurns; turn++)
        {
            bitmap = bitmap.Rotate90();
        }

        return bitmap;
    }

    public override string ToString()
    {
        var turned = QuarterTurns == 0 ? "not turned" : $"turned {QuarterTurns * 90} degrees (Rotate{QuarterTurns * 90})";
        return IsMirrored ? $"mirrored left to right (FlipHorizontal), then {turned}" : turned;
    }
}
