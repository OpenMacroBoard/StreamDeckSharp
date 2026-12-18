namespace OpenMacroBoard.SDK;

/// <summary>
/// Describes an area of a board that reports where it is touched.
/// </summary>
public sealed class TouchSurfaceInfo
{
    internal TouchSurfaceInfo(int id, OmbRectangle area, OmbSize size, DisplayInfo? display)
    {
        Id = id;
        Area = area;
        Size = size;
        Display = display;
    }

    /// <summary>
    /// Gets the index of this touch surface in <see cref="IMacroBoard.TouchSurfaces"/>.
    /// </summary>
    public int Id { get; }

    /// <summary>
    /// Gets the position of the touch surface on the board, in the coordinates of <see cref="IMacroBoard.Keys"/>.
    /// </summary>
    public OmbRectangle Area { get; }

    /// <summary>
    /// Gets the range of the positions the surface reports: x is 0 to width - 1, y is 0 to height - 1,
    /// starting at the top left corner.
    /// </summary>
    public OmbSize Size { get; }

    /// <summary>
    /// Gets the display that lies below this touch surface, or <see langword="null"/> if there is none.
    /// For a surface with a display, a touch position is a pixel of that display.
    /// </summary>
    public DisplayInfo? Display { get; }
}
