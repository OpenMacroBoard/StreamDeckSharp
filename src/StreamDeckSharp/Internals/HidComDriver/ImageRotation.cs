namespace StreamDeckSharp.Internals.HidComDriver;

/// <summary>
/// How an image has to be turned before it is sent to a device.
/// </summary>
[System.Diagnostics.CodeAnalysis.Experimental(StreamDeckSharp.Internals.InternalsDiagnostic.Id, Message = StreamDeckSharp.Internals.InternalsDiagnostic.Message)]
public enum ImageRotation
{
    /// <summary>
    /// The image is sent as it is.
    /// </summary>
    None = 0,

    /// <summary>
    /// The image is rotated by 90 degrees clockwise.
    /// </summary>
    Rotate90 = 90,

    /// <summary>
    /// The image is rotated by 180 degrees.
    /// </summary>
    Rotate180 = 180,

    /// <summary>
    /// The image is rotated by 270 degrees clockwise (90 degrees counterclockwise).
    /// </summary>
    Rotate270 = 270,
}
