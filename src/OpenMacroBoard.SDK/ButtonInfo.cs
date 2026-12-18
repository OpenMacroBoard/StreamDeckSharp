namespace OpenMacroBoard.SDK;

/// <summary>
/// Describes something on a board that can be pressed: a key, a touch sensor or the push
/// function of a dial.
/// </summary>
public sealed class ButtonInfo
{
    internal ButtonInfo(int id, OmbRectangle area, DisplayInfo? display)
    {
        Id = id;
        Area = area;
        Display = display;
    }

    /// <summary>
    /// Gets the index of this button in <see cref="IMacroBoard.Buttons"/>.
    /// </summary>
    public int Id { get; }

    /// <summary>
    /// Gets the position of the button on the board, in the coordinates of <see cref="IMacroBoard.Keys"/>.
    /// </summary>
    public OmbRectangle Area { get; }

    /// <summary>
    /// Gets the display that belongs to this button (the display of a key, or the light of a
    /// button), or <see langword="null"/> if the button has none.
    /// </summary>
    public DisplayInfo? Display { get; }
}
