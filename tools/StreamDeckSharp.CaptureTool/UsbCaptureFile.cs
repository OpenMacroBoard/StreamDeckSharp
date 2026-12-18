using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace StreamDeckSharp.CaptureTool;

/// <summary>
/// Reads USB captures: pcap files of USBPcap (Windows) and of usbmon (Linux, with headers
/// of 48 or 64 bytes). These are the files the RecordingGuide example writes, and what
/// Wireshark and tcpdump write when they record USB.
/// </summary>
public static class UsbCaptureFile
{
    private const uint MagicMicroseconds = 0xA1B2C3D4;
    private const uint MagicNanoseconds = 0xA1B23C4D;
    private const int GlobalHeaderSize = 24;
    private const int RecordHeaderSize = 16;

    private const uint LinkTypeUsbLinux = 189;
    private const uint LinkTypeUsbLinuxMapped = 220;
    private const uint LinkTypeUsbPcap = 249;

    private const byte TransferInterrupt = 1;
    private const byte TransferControl = 2;
    private const int SetupSize = 8;
    private const byte DirectionIn = 0x80;

    /// <summary>
    /// Turns the packets of one kind of capture into transfers. It is asked for every
    /// packet in the order of the file, because a request and its answer can be two packets.
    /// </summary>
    private interface IPacketReader
    {
        UsbTransfer ReadPacket(DateTimeOffset time, ReadOnlySpan<byte> packet);
    }

    /// <summary>
    /// Reads all transfers of a capture file, in the order of the file.
    /// </summary>
    /// <param name="path">The pcap file.</param>
    /// <exception cref="InvalidDataException">The file is no pcap file, or not a capture of USB.</exception>
    public static IReadOnlyList<UsbTransfer> Read(string path)
    {
        return Read(File.ReadAllBytes(path));
    }

    /// <summary>
    /// Reads all transfers of a capture, in the order of the capture.
    /// </summary>
    /// <param name="capture">The content of a pcap file.</param>
    /// <exception cref="InvalidDataException">The content is no pcap file, or not a capture of USB.</exception>
    public static IReadOnlyList<UsbTransfer> Read(ReadOnlySpan<byte> capture)
    {
        if (capture.Length < GlobalHeaderSize)
        {
            throw new InvalidDataException("Too short for a pcap file.");
        }

        var ticksPerFraction = BinaryPrimitives.ReadUInt32LittleEndian(capture) switch
        {
            MagicMicroseconds => 10.0,
            MagicNanoseconds => 0.01,
            _ => throw new InvalidDataException("Not a pcap file (pcapng and big-endian files are not supported)."),
        };

        var linkType = BinaryPrimitives.ReadUInt32LittleEndian(capture[20..]);

        IPacketReader reader = linkType switch
        {
            LinkTypeUsbPcap => new UsbPcapReader(),
            LinkTypeUsbLinux => new UsbmonReader(48),
            LinkTypeUsbLinuxMapped => new UsbmonReader(64),
            _ => throw new InvalidDataException($"Link type {linkType} is not a USB capture this tool knows."),
        };

        var transfers = new List<UsbTransfer>();
        var position = GlobalHeaderSize;

        while (position + RecordHeaderSize <= capture.Length)
        {
            var record = capture[position..];
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(record[8..]);

            if (length < 0 || RecordHeaderSize + length > record.Length)
            {
                // A capture that was cut off in the middle of a packet.
                break;
            }

            var seconds = BinaryPrimitives.ReadUInt32LittleEndian(record);
            var fraction = BinaryPrimitives.ReadUInt32LittleEndian(record[4..]);
            var time = DateTimeOffset.FromUnixTimeSeconds(seconds).AddTicks((long)(fraction * ticksPerFraction));

            var transfer = reader.ReadPacket(time, record.Slice(RecordHeaderSize, length));

            if (transfer is not null)
            {
                transfers.Add(transfer);
            }

            position += RecordHeaderSize + length;
        }

        return transfers;
    }

    private static bool IsToHost(ReadOnlySpan<byte> setup)
    {
        return (setup[0] & DirectionIn) != 0;
    }

    /// <summary>
    /// USBPcap (Windows): a packed header of at least 27 bytes that starts with its own
    /// length. A control transfer has one more byte, the stage. The packet of the setup
    /// stage has the eight bytes of the request and, for a request with data for the
    /// device, that data. What the device answers comes in a later packet of the same device.
    /// </summary>
    private sealed class UsbPcapReader : IPacketReader
    {
        private const int MinHeaderSize = 27;
        private const int ControlHeaderSize = 28;
        private const byte StageSetup = 0;

        private readonly Dictionary<(int Bus, int Device), byte[]> pendingRequests = [];

        public UsbTransfer ReadPacket(DateTimeOffset time, ReadOnlySpan<byte> packet)
        {
            if (packet.Length < MinHeaderSize)
            {
                return null;
            }

            var headerSize = BinaryPrimitives.ReadUInt16LittleEndian(packet);

            if (headerSize < MinHeaderSize || headerSize > packet.Length)
            {
                return null;
            }

            var bus = BinaryPrimitives.ReadUInt16LittleEndian(packet[17..]);
            var device = BinaryPrimitives.ReadUInt16LittleEndian(packet[19..]);
            var endpoint = packet[21];
            var data = packet[headerSize..];

            switch (packet[22])
            {
                case TransferInterrupt when !data.IsEmpty:
                    var kind = (endpoint & DirectionIn) != 0 ? UsbTransferKind.InterruptIn : UsbTransferKind.InterruptOut;
                    return new UsbTransfer(time, bus, device, endpoint & 0x7F, kind, [], data.ToArray());

                case TransferControl when headerSize >= ControlHeaderSize:
                    return ReadControl(time, (bus, device), packet[27], data);

                default:
                    return null;
            }
        }

        private UsbTransfer ReadControl(DateTimeOffset time, (int Bus, int Device) address, byte stage, ReadOnlySpan<byte> data)
        {
            if (stage == StageSetup)
            {
                if (data.Length < SetupSize)
                {
                    return null;
                }

                var setup = data[..SetupSize].ToArray();

                if (IsToHost(setup))
                {
                    pendingRequests[address] = setup;
                    return null;
                }

                pendingRequests.Remove(address);
                return new UsbTransfer(time, address.Bus, address.Device, 0, UsbTransferKind.ControlOut, setup, data[SetupSize..].ToArray());
            }

            if (data.IsEmpty || !pendingRequests.Remove(address, out var request))
            {
                return null;
            }

            return new UsbTransfer(time, address.Bus, address.Device, 0, UsbTransferKind.ControlIn, request, data.ToArray());
        }
    }

    /// <summary>
    /// usbmon (Linux): a header of 48 bytes (the RecordingGuide example, old tools) or
    /// 64 bytes (tcpdump, Wireshark). A request ("S", submit) and its answer ("C", complete)
    /// are two packets with the same ID, and only the request of a control transfer has the
    /// eight bytes that say what was asked for.
    /// </summary>
    private sealed class UsbmonReader : IPacketReader
    {
        private const byte Submit = (byte)'S';
        private const byte Complete = (byte)'C';
        private const int SetupOffset = 40;

        private readonly int headerSize;
        private readonly Dictionary<ulong, byte[]> pendingRequests = [];

        public UsbmonReader(int headerSize)
        {
            this.headerSize = headerSize;
        }

        public UsbTransfer ReadPacket(DateTimeOffset time, ReadOnlySpan<byte> packet)
        {
            if (packet.Length < headerSize)
            {
                return null;
            }

            var id = BinaryPrimitives.ReadUInt64LittleEndian(packet);
            var type = packet[8];
            var endpoint = packet[10];
            var device = packet[11];
            var bus = BinaryPrimitives.ReadUInt16LittleEndian(packet[12..]);
            var data = packet[headerSize..];

            switch (packet[9])
            {
                case TransferInterrupt when !data.IsEmpty:
                    var kind = (endpoint & DirectionIn) != 0 ? UsbTransferKind.InterruptIn : UsbTransferKind.InterruptOut;
                    return new UsbTransfer(time, bus, device, endpoint & 0x7F, kind, [], data.ToArray());

                case TransferControl when type == Submit && packet[14] == 0:
                    var setup = packet.Slice(SetupOffset, SetupSize).ToArray();

                    if (IsToHost(setup))
                    {
                        pendingRequests[id] = setup;
                        return null;
                    }

                    return new UsbTransfer(time, bus, device, 0, UsbTransferKind.ControlOut, setup, data.ToArray());

                case TransferControl when type == Complete && pendingRequests.Remove(id, out var request) && !data.IsEmpty:
                    return new UsbTransfer(time, bus, device, 0, UsbTransferKind.ControlIn, request, data.ToArray());

                default:
                    return null;
            }
        }
    }
}
