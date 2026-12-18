using System;

namespace StreamDeckSharp.CaptureTool;

/// <summary>
/// One transfer of a USB capture, the same for every kind of capture file: a request and
/// its answer are one transfer here, also where the file has two packets for them.
/// </summary>
/// <remarks>
/// <para>
/// A control request to the host without an answer (the device was gone, or it sent no
/// data) is not a transfer, and neither is an interrupt packet without data.
/// </para>
/// </remarks>
public sealed class UsbTransfer
{
    private const byte RequestGetReport = 0x01;
    private const byte RequestGetDescriptor = 0x06;
    private const byte RequestSetReport = 0x09;
    private const byte ReportTypeFeature = 0x03;

    internal UsbTransfer(DateTimeOffset time, int bus, int device, int endpoint, UsbTransferKind kind, byte[] setup, byte[] data)
    {
        Time = time;
        Bus = bus;
        Device = device;
        Endpoint = endpoint;
        Kind = kind;
        Setup = setup;
        Data = data;
    }

    /// <summary>
    /// Gets the time of the packet that had the data, on the clock of the computer that recorded.
    /// </summary>
    public DateTimeOffset Time { get; }

    /// <summary>
    /// Gets the number of the USB bus.
    /// </summary>
    public int Bus { get; }

    /// <summary>
    /// Gets the address of the device on its bus. A device gets a new one each time it is plugged in.
    /// </summary>
    public int Device { get; }

    /// <summary>
    /// Gets the number of the endpoint, without the bit for the direction.
    /// </summary>
    public int Endpoint { get; }

    /// <summary>
    /// Gets the kind of transfer.
    /// </summary>
    public UsbTransferKind Kind { get; }

    /// <summary>
    /// Gets the eight bytes of the request of a control transfer. Empty for other transfers.
    /// </summary>
    public ReadOnlyMemory<byte> Setup { get; }

    /// <summary>
    /// Gets the data: what the device answered or sent, or what was sent to it. A report
    /// starts with its report ID.
    /// </summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>
    /// Gets a value indicating whether this is the answer to "get feature report" of the HID class.
    /// </summary>
    public bool IsFeatureReportRead => IsClassRequest(UsbTransferKind.ControlIn, 0xA1, RequestGetReport) && Setup.Span[3] == ReportTypeFeature;

    /// <summary>
    /// Gets a value indicating whether this is "set feature report" of the HID class.
    /// </summary>
    public bool IsFeatureReportWrite => IsClassRequest(UsbTransferKind.ControlOut, 0x21, RequestSetReport) && Setup.Span[3] == ReportTypeFeature;

    /// <summary>
    /// Gets a value indicating whether this is the answer to "get descriptor".
    /// </summary>
    public bool IsDescriptor => Kind == UsbTransferKind.ControlIn && (Setup.Span[0] & 0x7F) is 0x00 or 0x01 && Setup.Span[1] == RequestGetDescriptor;

    /// <summary>
    /// Gets the kind of descriptor of a "get descriptor" request: 1 device, 2 configuration,
    /// 3 string, 0x22 HID report descriptor.
    /// </summary>
    public int DescriptorType => Setup.Span[3];

    /// <summary>
    /// Gets the index of the descriptor of a "get descriptor" request, for example which string.
    /// </summary>
    public int DescriptorIndex => Setup.Span[2];

    private bool IsClassRequest(UsbTransferKind kind, byte requestType, byte request)
    {
        return Kind == kind && Setup.Span[0] == requestType && Setup.Span[1] == request;
    }
}
