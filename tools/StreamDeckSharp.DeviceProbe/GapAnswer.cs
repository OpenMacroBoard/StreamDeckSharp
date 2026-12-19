namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// What a person said about two drawings of the same line, each made for another gap.
/// </summary>
internal enum GapAnswer
{
    /// <summary>
    /// The line of the first drawing goes on straighter behind the gap.
    /// </summary>
    First,

    /// <summary>
    /// The line of the second drawing goes on straighter behind the gap.
    /// </summary>
    Second,

    /// <summary>
    /// No difference to see.
    /// </summary>
    Same,
}
