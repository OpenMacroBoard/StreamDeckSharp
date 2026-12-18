using System;

namespace OpenMacroBoard.SDK;

/// <summary>
/// Tells which display got a new image.
/// </summary>
public class DisplayBitmapChangedEventArgs : EventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DisplayBitmapChangedEventArgs"/> class.
    /// </summary>
    /// <param name="display">The index of the display that got a new image.</param>
    public DisplayBitmapChangedEventArgs(int display)
    {
        Display = display;
    }

    /// <summary>
    /// Gets the index of the display that got a new image.
    /// </summary>
    public int Display { get; }
}
