namespace StreamDeckSharp.Internals.HidComDriver;

/// <summary>
/// The command a device expects for the image of its window (touch strip or info screen).
/// </summary>
[System.Diagnostics.CodeAnalysis.Experimental(StreamDeckSharp.Internals.InternalsDiagnostic.Id, Message = StreamDeckSharp.Internals.InternalsDiagnostic.Message)]
public enum WindowUpdateCommand
{
    /// <summary>
    /// "Update Window Image" (0x0B): the image of the whole window.
    /// </summary>
    FullWindow = 0,

    /// <summary>
    /// "Update Partial Window Image" (0x0C), used with the area of the whole window.
    /// </summary>
    PartialWindow = 1,
}
