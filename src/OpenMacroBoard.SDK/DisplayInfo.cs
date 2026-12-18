namespace OpenMacroBoard.SDK;

/// <summary>
/// Describes something on a board that can show an image: the display of a key, a screen
/// or a single light.
/// </summary>
/// <remarks>
/// <para>
/// A light that can only show one color is a display with a <see cref="Size"/> of one pixel.
/// </para>
/// </remarks>
public sealed class DisplayInfo
{
    internal DisplayInfo(int id, OmbRectangle area, OmbSize size)
    {
        Id = id;
        Area = area;
        Size = size;
    }

    /// <summary>
    /// Gets the index of this display in <see cref="IMacroBoard.Displays"/>.
    /// </summary>
    public int Id { get; }

    /// <summary>
    /// Gets the position of the display on the board, in the coordinates of <see cref="IMacroBoard.Keys"/>.
    /// </summary>
    public OmbRectangle Area { get; }

    /// <summary>
    /// Gets the number of pixels the display has. Images of another size are scaled to it.
    /// </summary>
    public OmbSize Size { get; }
}
