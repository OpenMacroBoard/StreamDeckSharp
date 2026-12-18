using System;

namespace OpenMacroBoard.SDK;

/// <summary>
/// Tells which dial was turned and how far.
/// </summary>
public class DialEventArgs : EventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DialEventArgs"/> class.
    /// </summary>
    /// <param name="dial">The index of the dial in <see cref="IMacroBoard.Dials"/>.</param>
    /// <param name="steps">The number of steps, positive for clockwise.</param>
    /// <param name="stepsPerTurn">The number of steps of one full turn of that dial.</param>
    public DialEventArgs(int dial, int steps, int stepsPerTurn)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepsPerTurn);

        Dial = dial;
        Steps = steps;
        Turns = (double)steps / stepsPerTurn;
    }

    /// <summary>
    /// Gets the index of the dial in <see cref="IMacroBoard.Dials"/>.
    /// </summary>
    public int Dial { get; }

    /// <summary>
    /// Gets the number of steps (notches) the dial was turned: positive for clockwise,
    /// negative for counter-clockwise.
    /// </summary>
    public int Steps { get; }

    /// <summary>
    /// Gets how far the dial was turned as a fraction of a full turn: 0.5 is half a turn
    /// clockwise, -0.25 a quarter turn counter-clockwise.
    /// </summary>
    public double Turns { get; }
}
