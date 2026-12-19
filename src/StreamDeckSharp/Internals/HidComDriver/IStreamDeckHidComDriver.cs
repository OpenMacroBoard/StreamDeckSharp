using OpenMacroBoard.SDK;
using System;
using System.Collections.Generic;

namespace StreamDeckSharp.Internals.HidComDriver;

/// <summary>
/// Interface that describes the StreamDeck HID communication.
/// </summary>
/// <remarks>
/// <para>
/// Unless there are new stream deck versions you likely don't have to deal with this interface
/// or implementations of it directly as a consumer of the library. Because this interface is
/// low level, some members may not have a good documentation or any at all.
/// </para>
/// <para>Implementations must be thread-safe.</para>
/// </remarks>
[System.Diagnostics.CodeAnalysis.Experimental(StreamDeckSharp.Internals.InternalsDiagnostic.Id, Message = StreamDeckSharp.Internals.InternalsDiagnostic.Message)]
public interface IStreamDeckHidComDriver
{
    /// <summary>
    /// Gets the header size.
    /// </summary>
    int HeaderSize { get; }

    /// <summary>
    /// Gets the report size.
    /// </summary>
    int ReportSize { get; }

    /// <summary>
    /// Gets the feature report length for the device.
    /// </summary>
    /// <remarks>
    /// <para>This is asserted (in debug mode). 0 if the length is not known: then nothing is asserted.</para>
    /// </remarks>
    int ExpectedFeatureReportLength { get; }

    /// <summary>
    /// Gets the output report length for the device.
    /// </summary>
    /// <remarks>
    /// <para>This is asserted (in debug mode). 0 if the length is not known: then nothing is asserted.</para>
    /// </remarks>
    int ExpectedOutputReportLength { get; }

    /// <summary>
    /// Gets the input report length for the device.
    /// </summary>
    /// <remarks>
    /// <para>This is asserted (in debug mode). 0 if the length is not known: then nothing is asserted.</para>
    /// </remarks>
    int ExpectedInputReportLength { get; }

    /// <summary>
    /// Gets the offset of the key information inside the key state report.
    /// </summary>
    int KeyReportOffset { get; }

    /// <summary>
    /// The ID of the feature that identifies the firmware version.
    /// </summary>
    byte FirmwareVersionFeatureId { get; }

    /// <summary>
    /// Gets the IDs of other features that may have the firmware version, for devices where it is
    /// not known which one they use. The first one of <see cref="FirmwareVersionFeatureId"/> and
    /// these that the device says it has is read.
    /// </summary>
    IReadOnlyList<byte> FirmwareVersionFallbackFeatureIds => [];

    /// <summary>
    /// Number of bytes to skip before the firmware version string starts.
    /// </summary>
    /// <remarks>
    /// <para>For details see property documentation of <see cref="SerialNumberReportSkip"/>.</para>
    /// </remarks>
    int FirmwareVersionReportSkip { get; }

    /// <summary>
    /// The ID of the feature that identifies the serial number.
    /// </summary>
    byte SerialNumberFeatureId { get; }

    /// <summary>
    /// Number of bytes to skip before the serial number string starts.
    /// </summary>
    /// <remarks>
    /// <para>For some reason some string reports have some "weird" data prefixed.
    /// I guess they are some binary encoded details or headers - no idea.
    /// This property can be tweaked so the resulting string doesn't contain
    /// strange Unicode characters.</para>
    /// </remarks>
    int SerialNumberReportSkip { get; }

    /// <summary>
    /// Limits the USB transfer speed.
    /// </summary>
    /// <remarks>
    /// <para>Some stream decks produce artifacts and glitches when data comes in to fast.
    /// I'm not sure if this happens because of this library or because of a bug in
    /// the stream deck's firmware but currently the work-around is to limit the transfer rate.
    /// This value has to be determined experimentally.</para>
    /// </remarks>
    double BytesPerSecondLimit { get; }

    /// <summary>
    /// Gets the native device key size in pixel.
    /// </summary>
    int KeyImageSize { get; }

    /// <summary>
    /// Key ID converter.
    /// </summary>
    /// <remarks>
    /// <para>
    /// See <see cref="IKeyIdMapper"/> for details.
    /// </para>
    /// </remarks>
    IKeyIdMapper KeyIdMapper { get; }

    /// <summary>
    /// Generate the payload for a given <paramref name="keyBitmap"/>.
    /// </summary>
    /// <param name="keyBitmap">The bitmap, in any size and not rotated.</param>
    /// <param name="jpegEncoder">The encoder to use if the device expects JPEG images.</param>
    byte[] GeneratePayload(KeyBitmap keyBitmap, IJpegEncoder jpegEncoder);

    /// <summary>
    /// Before the report is sent to the stream deck (human interface device) this is called to
    /// prepare meta information and details in the report header. This depends on the target device
    /// and has to be reverse engineered with a USB traffic analyzer.
    /// </summary>
    void PrepareDataForTransmission(
        byte[] data,
        int pageNumber,
        int payloadLength,
        int keyId,
        bool isLast
    );

    /// <summary>
    /// Generates a message to set a given brightness.
    /// </summary>
    byte[] GetBrightnessMessage(byte percent);

    /// <summary>
    /// Generates a message to show the vendor logo.
    /// </summary>
    byte[] GetLogoMessage();

    /// <summary>
    /// Creates the description of everything the device has. The default is a device that only has keys.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The displays and buttons that are not keys have to be in the order this driver uses for
    /// <see cref="GenerateDisplayPayload"/> and <see cref="IStreamDeckInputReceiver.OnButtonStates"/>,
    /// and every dial needs a push button if the device reports one.
    /// </para>
    /// </remarks>
    /// <param name="keys">The keys of the device.</param>
    BoardLayout CreateLayout(GridKeyLayout keys)
    {
        return BoardLayout.FromKeys(keys);
    }

    /// <summary>
    /// Reads an input report and tells the <paramref name="receiver"/> what it contains.
    /// The default reads the key states at <see cref="KeyReportOffset"/>.
    /// </summary>
    /// <param name="report">The input report, starting with the report ID.</param>
    /// <param name="receiver">Receives the content of the report.</param>
    void ReadInputReport(ReadOnlySpan<byte> report, IStreamDeckInputReceiver receiver)
    {
        ArgumentNullException.ThrowIfNull(receiver);

        if (report.Length > KeyReportOffset)
        {
            receiver.OnButtonStates(report[KeyReportOffset..]);
        }
    }

    /// <summary>
    /// Generate the payload for a display that is not the display of a key.
    /// </summary>
    /// <param name="extraDisplayId">The index of the display, counted from the first display after the keys.</param>
    /// <param name="bitmap">The bitmap, in any size and not rotated.</param>
    /// <param name="jpegEncoder">The encoder to use if the device expects JPEG images.</param>
    /// <exception cref="ArgumentOutOfRangeException">The device has no such display.</exception>
    byte[] GenerateDisplayPayload(int extraDisplayId, KeyBitmap bitmap, IJpegEncoder jpegEncoder)
    {
        throw new ArgumentOutOfRangeException(nameof(extraDisplayId));
    }

    /// <summary>
    /// Creates the messages that send a payload of <see cref="GenerateDisplayPayload"/> to the device.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The messages may all use <paramref name="buffer"/>: each one is sent before the next one is requested.
    /// </para>
    /// </remarks>
    /// <param name="extraDisplayId">The index of the display, counted from the first display after the keys.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="buffer">A buffer in the size of an output report that can be used for the messages.</param>
    /// <exception cref="ArgumentOutOfRangeException">The device has no such display.</exception>
    IEnumerable<StreamDeckHidMessage> GetDisplayMessages(int extraDisplayId, ReadOnlyMemory<byte> payload, byte[] buffer)
    {
        throw new ArgumentOutOfRangeException(nameof(extraDisplayId));
    }
}
