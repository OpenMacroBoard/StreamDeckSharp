namespace OpenMacroBoard.SDK;

/// <summary>
/// The kinds of touches a touch surface reports.
/// </summary>
public enum TouchGesture
{
    /// <summary>
    /// A short touch.
    /// </summary>
    Tap = 0,

    /// <summary>
    /// A touch that was held for a while.
    /// </summary>
    LongPress = 1,

    /// <summary>
    /// A finger that moved over the surface, from one position to another.
    /// </summary>
    Flick = 2,
}
