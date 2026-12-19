using StreamDeckSharp.Internals.HidComDriver;
using System;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// The drivers of the library the probe tries out. What works here works in the library
/// with the same driver and the same numbers.
/// </summary>
internal static class ProbeDrivers
{
    public static IStreamDeckHidComDriver Create(ImageProtocol protocol, int imageSize)
    {
        return protocol switch
        {
            ImageProtocol.MainJpeg => new HidComDriverStreamDeckJpeg { KeyImageSize = imageSize, Rotation = ImageRotation.None },
            ImageProtocol.MiniBmp => new HidComDriverStreamDeckMini { KeyImageSize = imageSize },
            ImageProtocol.OriginalBmp => new HidComDriverStreamDeck { KeyImageSize = imageSize },
            _ => throw new ArgumentOutOfRangeException(nameof(protocol)),
        };
    }

    /// <summary>
    /// Says how a result is to be read: the driver, and what it does to an image by itself.
    /// </summary>
    public static string Describe(ImageProtocol protocol)
    {
        return protocol switch
        {
            ImageProtocol.MainJpeg => "main protocol, JPEG (HidComDriverStreamDeckJpeg with Rotation = None)",
            ImageProtocol.MiniBmp => "Mini protocol, BMP (HidComDriverStreamDeckMini, which turns and flips every image itself)",
            ImageProtocol.OriginalBmp => "protocol of the first Stream Deck, BMP (HidComDriverStreamDeck, which turns every image by 180 degrees itself)",
            _ => protocol.ToString(),
        };
    }
}
