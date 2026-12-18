namespace OpenMacroBoard.SDK;

/// <summary>
/// Describes a dial that can be turned without a stop (a rotary encoder).
/// </summary>
public sealed class DialInfo
{
    internal DialInfo(int id, OmbRectangle area, int stepsPerTurn, ButtonInfo? button)
    {
        Id = id;
        Area = area;
        StepsPerTurn = stepsPerTurn;
        Button = button;
    }

    /// <summary>
    /// Gets the index of this dial in <see cref="IMacroBoard.Dials"/>.
    /// </summary>
    public int Id { get; }

    /// <summary>
    /// Gets the position of the dial on the board, in the coordinates of <see cref="IMacroBoard.Keys"/>.
    /// </summary>
    public OmbRectangle Area { get; }

    /// <summary>
    /// Gets the number of steps (notches) the dial reports for one full turn.
    /// </summary>
    public int StepsPerTurn { get; }

    /// <summary>
    /// Gets the button that is pressed by pushing the dial, or <see langword="null"/> if the
    /// dial can not be pushed.
    /// </summary>
    public ButtonInfo? Button { get; }
}
