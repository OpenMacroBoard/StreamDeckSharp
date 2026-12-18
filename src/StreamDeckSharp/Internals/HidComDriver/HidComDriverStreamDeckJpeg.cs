using OpenMacroBoard.SDK;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace StreamDeckSharp.Internals.HidComDriver;

/// <summary>
/// HID Stream Deck communication driver for JPEG based devices.
/// </summary>
/// <remarks>
/// <para>
/// This is the protocol Elgato calls the main protocol in the Stream Deck HID API documentation
/// (https://docs.elgato.com/streamdeck/hid/). Besides keys it knows a window (a touch strip
/// or an info screen), touch sensors with a light, and dials.
/// </para>
/// <para>
/// The displays after the keys are the window (if the device has one) and then the lights of
/// the sensors. The buttons after the keys are the sensors and then the push buttons of the dials.
/// </para>
/// </remarks>
[System.Diagnostics.CodeAnalysis.Experimental(StreamDeckSharp.Internals.InternalsDiagnostic.Id, Message = StreamDeckSharp.Internals.InternalsDiagnostic.Message)]
public sealed class HidComDriverStreamDeckJpeg
    : IStreamDeckHidComDriver
{
    private const byte OutputReportId = 0x02;
    private const byte FeatureReportId = 0x03;

    private const byte InputCommandButtons = 0x00;
    private const byte InputCommandTouch = 0x02;
    private const byte InputCommandDials = 0x03;

    private const byte OutputCommandKeyImage = 0x07;
    private const byte OutputCommandWindowImage = 0x0B;
    private const byte OutputCommandPartialWindowImage = 0x0C;

    private const byte FeatureCommandFillKey = 0x06;

    private const int InputPayloadOffset = 4;
    private const int WindowHeaderSize = 8;
    private const int PartialWindowHeaderSize = 16;

    /// <inheritdoc/>
    public int HeaderSize => 8;

    /// <inheritdoc/>
    public int ReportSize => 1024;

    /// <inheritdoc/>
    public int ExpectedFeatureReportLength => 32;

    /// <inheritdoc/>
    public int ExpectedOutputReportLength => 1024;

    /// <inheritdoc/>
    public int ExpectedInputReportLength => 512;

    /// <inheritdoc/>
    public int KeyReportOffset => InputPayloadOffset;

    /// <inheritdoc/>
    public byte FirmwareVersionFeatureId => 5;

    /// <inheritdoc/>
    public byte SerialNumberFeatureId => 6;

    /// <inheritdoc/>
    public int FirmwareVersionReportSkip => 6;

    /// <inheritdoc/>
    public int SerialNumberReportSkip => 2;

    /// <inheritdoc/>
    public double BytesPerSecondLimit { get; init; } = double.PositiveInfinity;

    /// <inheritdoc/>
    public required int KeyImageSize { get; init; }

    /// <summary>
    /// Gets how images have to be turned before they are sent to the device.
    /// </summary>
    public ImageRotation Rotation { get; init; } = ImageRotation.Rotate180;

    /// <summary>
    /// Gets the position of the window (touch strip or info screen) on the board, in the
    /// coordinates of the keys. Its size is the size of the window image. Empty for a device
    /// without a window.
    /// </summary>
    public OmbRectangle WindowArea { get; init; }

    /// <summary>
    /// Gets the command the device expects for the image of the window.
    /// </summary>
    public WindowUpdateCommand WindowUpdate { get; init; }

    /// <summary>
    /// Gets a value indicating whether the window reports touches.
    /// </summary>
    public bool WindowHasTouch { get; init; }

    /// <summary>
    /// Gets the positions of the touch sensors the device reports as buttons after its keys.
    /// Each one has a light that shows one color.
    /// </summary>
    public IReadOnlyList<OmbRectangle> SensorAreas { get; init; } = [];

    /// <summary>
    /// Gets the index the device uses for its first sensor. The device numbers the sensors
    /// after its keys, so this is the number of keys.
    /// </summary>
    public int FirstSensorIndex { get; init; }

    /// <summary>
    /// Gets the positions of the dials.
    /// </summary>
    public IReadOnlyList<OmbRectangle> DialAreas { get; init; } = [];

    /// <summary>
    /// Gets the number of steps the dials report for one full turn.
    /// </summary>
    public int DialStepsPerTurn { get; init; } = 30;

    /// <inheritdoc/>
    public IKeyIdMapper KeyIdMapper => CommonKeyMappers.Identity;

    private bool HasWindow => !WindowArea.IsEmpty;

    /// <inheritdoc/>
    public byte[] GeneratePayload(KeyBitmap keyBitmap, IJpegEncoder jpegEncoder)
    {
        ArgumentNullException.ThrowIfNull(keyBitmap);
        ArgumentNullException.ThrowIfNull(jpegEncoder);

        return EncodeForDevice(keyBitmap.Resize(KeyImageSize, KeyImageSize), jpegEncoder);
    }

    /// <inheritdoc/>
    public void PrepareDataForTransmission(
        byte[] data,
        int pageNumber,
        int payloadLength,
        int keyId,
        bool isLast
    )
    {
        ArgumentNullException.ThrowIfNull(data);

        data[0] = OutputReportId;
        data[1] = OutputCommandKeyImage;
        data[2] = (byte)keyId;
        data[3] = (byte)(isLast ? 1 : 0);
        data[4] = (byte)(payloadLength & 255);
        data[5] = (byte)(payloadLength >> 8);
        data[6] = (byte)(pageNumber & 255);
        data[7] = (byte)(pageNumber >> 8);
    }

    /// <inheritdoc/>
    public byte[] GetBrightnessMessage(byte percent)
    {
        if (percent > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(percent));
        }

        var buffer = new byte[]
        {
            0x03, 0x08, 0x64, 0x23, 0xB8, 0x01, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0xA5, 0x49, 0xCD, 0x02, 0xFE, 0x7F, 0x00, 0x00,
        };

        buffer[2] = percent;
        buffer[3] = 0x23;  // 0x23, sometimes 0x27

        return buffer;
    }

    /// <inheritdoc/>
    public byte[] GetLogoMessage()
    {
        return [0x03, 0x02];
    }

    /// <inheritdoc/>
    public BoardLayout CreateLayout(GridKeyLayout keys)
    {
        var builder = new BoardLayoutBuilder(keys);

        if (HasWindow)
        {
            var window = builder.AddDisplay(WindowArea);

            if (WindowHasTouch)
            {
                builder.AddTouchSurface(WindowArea, WindowArea.Size, window);
            }
        }

        foreach (var sensorArea in SensorAreas)
        {
            var light = builder.AddDisplay(sensorArea, new OmbSize(1, 1));
            builder.AddButton(sensorArea, light);
        }

        foreach (var dialArea in DialAreas)
        {
            var pushButton = builder.AddButton(dialArea);
            builder.AddDial(dialArea, DialStepsPerTurn, pushButton);
        }

        return builder.Build();
    }

    /// <inheritdoc/>
    public void ReadInputReport(ReadOnlySpan<byte> report, IStreamDeckInputReceiver receiver)
    {
        ArgumentNullException.ThrowIfNull(receiver);

        if (report.Length <= InputPayloadOffset)
        {
            return;
        }

        var payload = report[InputPayloadOffset..];

        switch (report[1])
        {
            case InputCommandButtons:
                receiver.OnButtonStates(payload);
                break;

            case InputCommandTouch when WindowHasTouch:
                ReadTouch(payload, receiver);
                break;

            case InputCommandDials when DialAreas.Count > 0 && payload.Length > DialAreas.Count:
                ReadDials(payload, receiver);
                break;
        }
    }

    /// <inheritdoc/>
    public byte[] GenerateDisplayPayload(int extraDisplayId, KeyBitmap bitmap, IJpegEncoder jpegEncoder)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentNullException.ThrowIfNull(jpegEncoder);

        if (IsWindow(extraDisplayId))
        {
            return EncodeForDevice(bitmap.Resize(WindowArea.Width, WindowArea.Height), jpegEncoder);
        }

        ThrowIfNoSensor(extraDisplayId);

        // The light of a sensor shows one color: the average of the image.
        var pixel = ((IKeyBitmapDataAccess)bitmap.Resize(1, 1)).GetData().Span;
        return [pixel[2], pixel[1], pixel[0]];
    }

    /// <inheritdoc/>
    public IEnumerable<StreamDeckHidMessage> GetDisplayMessages(int extraDisplayId, ReadOnlyMemory<byte> payload, byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        if (IsWindow(extraDisplayId))
        {
            return GetWindowMessages(payload, buffer);
        }

        ThrowIfNoSensor(extraDisplayId);

        if (payload.Length != 3)
        {
            throw new ArgumentException("The payload of a sensor light is one color (three bytes).", nameof(payload));
        }

        // The sensors follow the keys in the numbering of the device.
        var sensorId = extraDisplayId - (HasWindow ? 1 : 0);
        var color = payload.Span;

        return
        [
            new StreamDeckHidMessage(
                true,
                [FeatureReportId, FeatureCommandFillKey, (byte)(FirstSensorIndex + sensorId), color[0], color[1], color[2]]
            ),
        ];
    }

    private static void ReadTouch(ReadOnlySpan<byte> payload, IStreamDeckInputReceiver receiver)
    {
        const int positionOffset = 2;
        const int endPositionOffset = 6;

        if (payload.Length < endPositionOffset + 4)
        {
            return;
        }

        var position = ReadPoint(payload[positionOffset..]);

        switch (payload[0])
        {
            case 0x01:
                receiver.OnTouch(TouchGesture.Tap, position, position);
                break;

            case 0x02:
                receiver.OnTouch(TouchGesture.LongPress, position, position);
                break;

            case 0x03:
                receiver.OnTouch(TouchGesture.Flick, position, ReadPoint(payload[endPositionOffset..]));
                break;
        }
    }

    private static OmbPoint ReadPoint(ReadOnlySpan<byte> data)
    {
        return new OmbPoint(
            BinaryPrimitives.ReadUInt16LittleEndian(data),
            BinaryPrimitives.ReadUInt16LittleEndian(data[2..])
        );
    }

    private static void WriteWindowHeader(Span<byte> header, int chunkIndex, int chunkSize, bool isLast)
    {
        header[0] = OutputReportId;
        header[1] = OutputCommandWindowImage;
        header[2] = 0;
        header[3] = (byte)(isLast ? 1 : 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header[4..], (ushort)chunkSize);
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], (ushort)chunkIndex);
    }

    private void ReadDials(ReadOnlySpan<byte> payload, IStreamDeckInputReceiver receiver)
    {
        var values = payload.Slice(1, DialAreas.Count);

        switch (payload[0])
        {
            case 0x00:
                receiver.OnDialButtonStates(values);
                break;

            case 0x01:
                receiver.OnDialRotation(MemoryMarshal.Cast<byte, sbyte>(values));
                break;
        }
    }

    private bool IsWindow(int extraDisplayId)
    {
        return HasWindow && extraDisplayId == 0;
    }

    private void ThrowIfNoSensor(int extraDisplayId)
    {
        var sensorId = extraDisplayId - (HasWindow ? 1 : 0);

        if (sensorId < 0 || sensorId >= SensorAreas.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(extraDisplayId));
        }
    }

    private byte[] EncodeForDevice(KeyBitmap bitmap, IJpegEncoder jpegEncoder)
    {
        var deviceBitmap = Rotation switch
        {
            ImageRotation.Rotate90 => bitmap.Rotate90(),
            ImageRotation.Rotate180 => bitmap.Rotate180(),
            ImageRotation.Rotate270 => bitmap.Rotate270(),
            ImageRotation.None => bitmap,
            _ => throw new InvalidOperationException($"Unknown rotation: {Rotation}"),
        };

        var pixels = ((IKeyBitmapDataAccess)deviceBitmap).GetData().Span;
        return jpegEncoder.Encode(pixels, deviceBitmap.Width, deviceBitmap.Height);
    }

    private IEnumerable<StreamDeckHidMessage> GetWindowMessages(ReadOnlyMemory<byte> payload, byte[] buffer)
    {
        var isPartial = WindowUpdate == WindowUpdateCommand.PartialWindow;
        var headerSize = isPartial ? PartialWindowHeaderSize : WindowHeaderSize;
        var maxChunkSize = ReportSize - headerSize;
        var chunkCount = Math.Max(1, (payload.Length + maxChunkSize - 1) / maxChunkSize);

        for (var chunkIndex = 0; chunkIndex < chunkCount; chunkIndex++)
        {
            var offset = chunkIndex * maxChunkSize;
            var chunkSize = Math.Min(maxChunkSize, payload.Length - offset);
            var isLast = chunkIndex == chunkCount - 1;

            payload.Slice(offset, chunkSize).CopyTo(buffer.AsMemory(headerSize));

            if (isPartial)
            {
                WritePartialWindowHeader(buffer, chunkIndex, chunkSize, isLast);
            }
            else
            {
                WriteWindowHeader(buffer, chunkIndex, chunkSize, isLast);
            }

            yield return new StreamDeckHidMessage(false, buffer);
        }
    }

    private void WritePartialWindowHeader(Span<byte> header, int chunkIndex, int chunkSize, bool isLast)
    {
        // The position and size are those of the image as the user sees it ("logical
        // coordinates"), also for a device that wants the image data rotated.
        header[0] = OutputReportId;
        header[1] = OutputCommandPartialWindowImage;
        BinaryPrimitives.WriteUInt16LittleEndian(header[2..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header[4..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], (ushort)WindowArea.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)WindowArea.Height);
        header[10] = (byte)(isLast ? 1 : 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header[11..], (ushort)chunkIndex);
        BinaryPrimitives.WriteUInt16LittleEndian(header[13..], (ushort)chunkSize);
        header[15] = 0;
    }
}
