namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// The way a device takes images.
/// </summary>
internal enum ImageProtocol
{
    /// <summary>
    /// What Elgato's documentation calls the main protocol: JPEG images with the
    /// "Update Key Image" command.
    /// </summary>
    MainJpeg,

    /// <summary>
    /// The protocol of the Mini family: BMP images.
    /// </summary>
    MiniBmp,

    /// <summary>
    /// The protocol of the first Stream Deck: BMP images in two reports of 8191 bytes.
    /// </summary>
    OriginalBmp,
}
