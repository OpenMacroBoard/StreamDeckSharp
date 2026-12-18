using System;

namespace OpenMacroBoard.SDK;

/// <summary>
/// Tells which button was pressed or released.
/// </summary>
public class ButtonEventArgs : EventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ButtonEventArgs"/> class.
    /// </summary>
    /// <param name="button">The index of the button in <see cref="IMacroBoard.Buttons"/>.</param>
    /// <param name="isDown">A flag that determines if the button was pressed or released.</param>
    public ButtonEventArgs(int button, bool isDown)
    {
        Button = button;
        IsDown = isDown;
    }

    /// <summary>
    /// Gets the index of the button in <see cref="IMacroBoard.Buttons"/>. For a key it is
    /// the same number as the index of the key.
    /// </summary>
    public int Button { get; }

    /// <summary>
    /// Gets a value indicating whether the button was pressed (<see langword="true"/>) or released.
    /// </summary>
    public bool IsDown { get; }
}
