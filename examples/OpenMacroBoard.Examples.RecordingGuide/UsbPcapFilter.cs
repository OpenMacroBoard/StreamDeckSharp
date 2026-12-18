using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// Reduces USB captures (USBPcap of Windows, usbmon of Linux) to the packets of Elgato
/// devices. A capture contains every device of a hub or of the whole computer, also
/// keyboards, so everything that is not from or to a device with Elgato's vendor ID is
/// dropped before the capture is kept.
/// </summary>
internal static class UsbPcapFilter
{
    public const int ElgatoVendorId = 0x0FD9;

    private const uint PcapMagic = 0xA1B2C3D4;
    private const int GlobalHeaderSize = 24;
    private const int RecordHeaderSize = 16;
    private const uint LinkTypeUsbPcap = 249;
    private const uint LinkTypeUsbLinux = 189;
    private const uint LinkTypeUsbLinuxMapped = 220;
    private const int DeviceDescriptorSize = 18;
    private const int MaxPendingPackets = 64;

    /// <summary>
    /// Writes the packets of Elgato devices of all input files, ordered by time, to one file.
    /// </summary>
    /// <returns>The number of packets read and kept. Nothing is written if none is kept.</returns>
    public static (int Read, int Kept) Filter(IReadOnlyList<string> inputFiles, string outputFile)
    {
        byte[] globalHeader = null;
        var kept = new List<(ulong Time, int Order, byte[] Record)>();
        var read = 0;

        foreach (var file in inputFiles.Where(File.Exists))
        {
            var bytes = File.ReadAllBytes(file);

            if (bytes.Length < GlobalHeaderSize || BinaryPrimitives.ReadUInt32LittleEndian(bytes) != PcapMagic)
            {
                continue;
            }

            // Files of different kinds can not be put into one file.
            if (globalHeader is not null && !bytes.AsSpan(20, 4).SequenceEqual(globalHeader.AsSpan(20, 4)))
            {
                continue;
            }

            globalHeader ??= bytes[..GlobalHeaderSize];
            read += FilterFile(bytes, kept);
        }

        if (kept.Count == 0 || globalHeader is null)
        {
            return (read, 0);
        }

        using var output = File.Create(outputFile);
        output.Write(globalHeader);

        foreach (var (_, _, record) in kept.OrderBy(k => k.Time).ThenBy(k => k.Order))
        {
            output.Write(record);
        }

        return (read, kept.Count);
    }

    private static int FilterFile(byte[] bytes, List<(ulong Time, int Order, byte[] Record)> kept)
    {
        var format = PacketFormat.Create(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(20)));

        if (format is null)
        {
            return 0;
        }

        // What is known about each device address of the capture: true for an Elgato device,
        // false for another one. Packets of an address nothing is known about yet wait: a
        // device is asked for its descriptor before it answers with it.
        var isElgato = new Dictionary<(int Bus, int Device), bool>();
        var pending = new Dictionary<(int Bus, int Device), List<(ulong Time, int Order, byte[] Record)>>();

        var read = 0;
        var position = GlobalHeaderSize;

        while (position + RecordHeaderSize <= bytes.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(position + 8));
            var end = position + RecordHeaderSize + length;

            if (length < 0 || end > bytes.Length)
            {
                // A capture that was cut off in the middle of a packet.
                break;
            }

            var record = bytes[position..end];
            var packet = record.AsSpan(RecordHeaderSize);
            position = end;
            read++;

            if (packet.Length < format.HeaderSize)
            {
                continue;
            }

            var time = ((ulong)BinaryPrimitives.ReadUInt32LittleEndian(record) * 1_000_000) + BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(4));
            var entry = (time, kept.Count + read, record);
            var address = format.ReadAddress(packet);
            var vendor = format.ReadVendorOfDeviceDescriptor(packet);

            if (vendor is not null)
            {
                pending.Remove(address, out var waiting);

                if (address.Device == 0)
                {
                    // Address 0 is what every device has before it gets its own, so what is
                    // learned here says nothing about the next packet to that address.
                    if (vendor == ElgatoVendorId)
                    {
                        kept.AddRange(waiting ?? []);
                        kept.Add(entry);
                    }

                    continue;
                }

                isElgato[address] = vendor == ElgatoVendorId;

                if (waiting is not null && vendor == ElgatoVendorId)
                {
                    kept.AddRange(waiting);
                }
            }

            if (!isElgato.TryGetValue(address, out var known))
            {
                if (!pending.TryGetValue(address, out var list))
                {
                    list = [];
                    pending[address] = list;
                }

                if (list.Count < MaxPendingPackets)
                {
                    list.Add(entry);
                }
            }
            else if (known)
            {
                kept.Add(entry);
            }
        }

        return read;
    }

    private static bool IsDeviceDescriptor(ReadOnlySpan<byte> data)
    {
        return data.Length >= DeviceDescriptorSize
            && data[0] == DeviceDescriptorSize
            && data[1] == 0x01
            && data[17] >= 1;
    }

    /// <summary>
    /// How the packets of one kind of capture are laid out.
    /// </summary>
    private abstract class PacketFormat
    {
        public abstract int HeaderSize { get; }

        /// <summary>
        /// Returns the format for a link type of a pcap file, or null for an unknown one.
        /// </summary>
        public static PacketFormat Create(uint linkType)
        {
            return linkType switch
            {
                LinkTypeUsbPcap => new UsbPcapFormat(),
                LinkTypeUsbLinux => new LinuxFormat(48),
                LinkTypeUsbLinuxMapped => new LinuxFormat(64),
                _ => null,
            };
        }

        public abstract (int Bus, int Device) ReadAddress(ReadOnlySpan<byte> packet);

        /// <summary>
        /// Returns the vendor ID if the packet is the answer to "get device descriptor".
        /// </summary>
        public abstract int? ReadVendorOfDeviceDescriptor(ReadOnlySpan<byte> packet);
    }

    /// <summary>
    /// USBPcap (Windows): a packed header of at least 27 bytes with its own length in front.
    /// </summary>
    private sealed class UsbPcapFormat : PacketFormat
    {
        private const byte TransferControl = 2;

        public override int HeaderSize => 27;

        public override (int Bus, int Device) ReadAddress(ReadOnlySpan<byte> packet)
        {
            return (BinaryPrimitives.ReadUInt16LittleEndian(packet[17..]), BinaryPrimitives.ReadUInt16LittleEndian(packet[19..]));
        }

        public override int? ReadVendorOfDeviceDescriptor(ReadOnlySpan<byte> packet)
        {
            var headerLength = BinaryPrimitives.ReadUInt16LittleEndian(packet);

            if (packet[22] != TransferControl || headerLength < HeaderSize || headerLength > packet.Length)
            {
                return null;
            }

            var data = packet[headerLength..];

            // Newer versions of USBPcap record only the descriptor, older ones the eight bytes
            // of the request in front of it.
            foreach (var offset in new[] { 0, 8 })
            {
                if (data.Length >= offset && IsDeviceDescriptor(data[offset..]))
                {
                    return BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 8)..]);
                }
            }

            return null;
        }
    }

    /// <summary>
    /// usbmon (Linux): a header of 48 bytes (this program, old tools) or 64 bytes (tcpdump,
    /// Wireshark). A request ("S") and its answer ("C") are two packets with the same ID,
    /// and only the request says what was asked for.
    /// </summary>
    private sealed class LinuxFormat : PacketFormat
    {
        private const byte TransferControl = 2;
        private const byte Submit = (byte)'S';
        private const byte Complete = (byte)'C';

        private readonly HashSet<ulong> descriptorRequests = [];

        public LinuxFormat(int headerSize)
        {
            HeaderSize = headerSize;
        }

        public override int HeaderSize { get; }

        public override (int Bus, int Device) ReadAddress(ReadOnlySpan<byte> packet)
        {
            return (BinaryPrimitives.ReadUInt16LittleEndian(packet[12..]), packet[11]);
        }

        public override int? ReadVendorOfDeviceDescriptor(ReadOnlySpan<byte> packet)
        {
            if (packet[9] != TransferControl)
            {
                return null;
            }

            var id = BinaryPrimitives.ReadUInt64LittleEndian(packet);

            // The request: byte 14 is 0 if the eight bytes of the request are at 40. "Get
            // descriptor" from a device is 80 06, and the kind of descriptor (1 = device) is
            // the upper byte of the value that follows.
            if (packet[8] == Submit)
            {
                if (packet[14] == 0 && packet[40] == 0x80 && packet[41] == 0x06 && packet[43] == 0x01)
                {
                    descriptorRequests.Add(id);
                }

                return null;
            }

            if (packet[8] != Complete || !descriptorRequests.Remove(id))
            {
                return null;
            }

            var data = packet[HeaderSize..];

            return IsDeviceDescriptor(data) ? BinaryPrimitives.ReadUInt16LittleEndian(data[8..]) : null;
        }
    }
}
