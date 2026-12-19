using System;
using System.Linq;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// The keys of a device as rows and columns, and how the device numbers them. A position
/// counts row by row from the top left; a device index is what the device uses.
/// </summary>
/// <param name="CountX">The number of columns.</param>
/// <param name="CountY">The number of rows.</param>
/// <param name="First">The device index of the key at the top left.</param>
/// <param name="StepX">What is added to the device index for the next column.</param>
/// <param name="StepY">What is added to the device index for the next row.</param>
internal sealed record KeyGrid(int CountX, int CountY, int First, int StepX, int StepY)
{
    public int Count => CountX * CountY;

    /// <summary>
    /// Gets a value indicating whether the device counts like a position does. Elgato's
    /// documentation shows this numbering for all devices it describes.
    /// </summary>
    public bool IsRowByRowFromTopLeft => Enumerable.Range(0, Count).All(p => DeviceIndex(p) == p);

    /// <summary>
    /// Works out the grid from the device indexes of the four keys in the corners.
    /// </summary>
    /// <returns>Null if no grid that is numbered along rows or along columns has these corners.</returns>
    public static KeyGrid? FromCorners(int topLeft, int topRight, int bottomLeft, int bottomRight)
    {
        var corners = new[] { topLeft, topRight, bottomLeft, bottomRight };
        var total = corners.Max() - corners.Min() + 1;
        var across = topRight - topLeft;
        var down = bottomLeft - topLeft;

        if (bottomRight != topLeft + across + down)
        {
            return null;
        }

        // Numbered along the rows: the next key in a row is one further.
        var columns = Math.Abs(across) + 1;

        if (total % columns == 0 && Math.Abs(down) == ((total / columns) - 1) * columns)
        {
            return new KeyGrid(columns, total / columns, topLeft, Math.Sign(across), Math.Sign(down) * columns);
        }

        // Numbered along the columns.
        var rows = Math.Abs(down) + 1;

        if (total % rows == 0 && Math.Abs(across) == ((total / rows) - 1) * rows)
        {
            return new KeyGrid(total / rows, rows, topLeft, Math.Sign(across) * rows, Math.Sign(down));
        }

        return null;
    }

    public int DeviceIndex(int position)
    {
        return First + (position % CountX * StepX) + (position / CountX * StepY);
    }

    /// <summary>
    /// Returns the position of a key, or null if the device index is not one of the keys
    /// (the Neo, for example, reports its two touch sensors after its keys).
    /// </summary>
    public int? Position(int deviceIndex)
    {
        for (var position = 0; position < Count; position++)
        {
            if (DeviceIndex(position) == deviceIndex)
            {
                return position;
            }
        }

        return null;
    }
}
