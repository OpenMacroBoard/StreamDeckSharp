using Microsoft.Win32.SafeHandles;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// <para>Records the USB traffic on Linux with the kernel's own monitor (module "usbmon"). The
/// device <c>/dev/usbmon0</c> delivers every packet of all USB buses: a header of 48 bytes
/// followed by the data. That is exactly what a pcap file with link type 189 (USB Linux)
/// contains, so the packets are written as they come and Wireshark can open the file.</para>
/// <para>Reading the device needs root rights, and no other tool.</para>
/// </summary>
internal sealed partial class UsbmonCapture : IUsbCapture, IDisposable
{
    public const string DefaultDevice = "/dev/usbmon0";

    private const int HeaderSize = 48;
    private const int MaxDataSize = 4 * 1024 * 1024;
    private const uint LinkTypeUsbLinux = 189;

    /// <summary>
    /// Request to the kernel (drivers/usb/mon/mon_bin.c): the number of lost packets.
    /// </summary>
    private const uint RequestStats = 0x80089203;

    /// <summary>
    /// Request to the kernel: set the size of its buffer. 1200 KiB is the largest it takes.
    /// </summary>
    private const uint RequestRingSize = 0x9204;
    private const int RingSize = 1200 * 1024;

    private readonly Lock gate = new();
    private readonly FileStream device;
    private readonly FileStream output;
    private readonly RunLog log;

    private long packets;
    private bool stopped;
    private string failure = string.Empty;

    private UsbmonCapture(string devicePath, string file, RunLog log)
    {
        Description = $"all USB buses ({devicePath})";
        Files = [file];
        this.log = log;

        device = OpenDevice(devicePath);

        try
        {
            output = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Read);
        }
        catch
        {
            device.Dispose();
            throw;
        }
    }

    public IReadOnlyList<string> Files { get; }

    public string Description { get; }

    /// <summary>
    /// Checks whether recording is possible, and loads the kernel module if this process may do that.
    /// </summary>
    /// <returns>An empty text if recording is possible, otherwise what is in the way.</returns>
    public static string Prepare(string devicePath)
    {
        if (!File.Exists(devicePath) && Environment.IsPrivilegedProcess)
        {
            Run("modprobe", "usbmon");

            // The device file appears a moment after the module was loaded.
            for (var i = 0; i < 20 && !File.Exists(devicePath); i++)
            {
                Thread.Sleep(100);
            }
        }

        if (!File.Exists(devicePath))
        {
            return $"{devicePath} does not exist: the kernel module usbmon is not loaded (sudo modprobe usbmon).";
        }

        try
        {
            using var stream = OpenDevice(devicePath);
            return string.Empty;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return $"{devicePath} can not be read ({ex.Message}).";
        }
    }

    /// <summary>
    /// Runs this program again with sudo in the same terminal and waits for it.
    /// </summary>
    /// <returns>The exit code of that run, or null if sudo could not be started.</returns>
    public static int? RunAgainWithSudo()
    {
        var program = Environment.ProcessPath;

        if (program is null)
        {
            return null;
        }

        // Started as "dotnet Program.dll ...": the first argument is the program itself.
        var arguments = Environment.GetCommandLineArgs();
        var isHost = Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        var passOn = isHost ? arguments : arguments.Skip(1);

        var startInfo = new ProcessStartInfo("sudo") { UseShellExecute = false };

        // sudo does not pass the environment on, and a .NET that is not installed for the
        // whole system is only found through this variable.
        var dotnetRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");

        if (!string.IsNullOrEmpty(dotnetRoot))
        {
            startInfo.ArgumentList.Add("env");
            startInfo.ArgumentList.Add($"DOTNET_ROOT={dotnetRoot}");
        }

        startInfo.ArgumentList.Add(program);

        foreach (var argument in passOn)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo);

            if (process is null)
            {
                return null;
            }

            process.WaitForExit();
            return process.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // There is no sudo.
            return null;
        }
    }

    /// <summary>
    /// Gives a folder that was created with sudo back to the user who called sudo.
    /// </summary>
    public static void GiveBackToUser(params string[] paths)
    {
        var user = Environment.GetEnvironmentVariable("SUDO_UID");
        var group = Environment.GetEnvironmentVariable("SUDO_GID");

        if (!OperatingSystem.IsLinux() || !Environment.IsPrivilegedProcess || !IsNumber(user) || !IsNumber(group))
        {
            return;
        }

        foreach (var path in paths.Where(Directory.Exists))
        {
            Run("chown", "-R", $"{user}:{group}", path);
        }
    }

    public static UsbmonCapture Start(string devicePath, string folder, RunLog log)
    {
        var capture = new UsbmonCapture(devicePath, Path.Combine(folder, "raw-usbmon.pcap"), log);

        capture.WriteFileHeader();
        var ringSizeSet = capture.Control(RequestRingSize, RingSize);

        var thread = new Thread(capture.ReadLoop) { IsBackground = true, Name = "usbmon reader" };
        thread.Start();

        log.Write("capture-started", ("tool", "usbmon"), ("device", devicePath), ("ringSizeSet", ringSizeSet));

        return capture;
    }

    public void Stop()
    {
        lock (gate)
        {
            if (stopped)
            {
                return;
            }
        }

        // Let the last packets arrive.
        Thread.Sleep(1500);

        long lost;

        lock (gate)
        {
            stopped = true;
            lost = ReadLostPackets();
            output.Dispose();
        }

        // The reader thread is still waiting for the next packet and can not be interrupted.
        // It holds the device open until the program ends; nothing is written any more.
        device.Dispose();

        log.Write("capture-stopped", ("packets", packets), ("lostPackets", lost), ("failure", failure));

        if (failure.Length > 0)
        {
            Console.WriteLine($"! The recording ended early: {failure}");
        }

        if (lost > 0)
        {
            Console.WriteLine($"! The kernel dropped {lost} packet(s): the recording has gaps.");
        }
    }

    public void Dispose()
    {
        Stop();
    }

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int IoctlValue(SafeFileHandle descriptor, nuint request, nint value);

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int IoctlStats(SafeFileHandle descriptor, nuint request, out ulong stats);

    private static FileStream OpenDevice(string devicePath)
    {
        // No buffer: every read has to go to the kernel as it is.
        return new FileStream(devicePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0);
    }

    private static bool IsNumber(string text)
    {
        return !string.IsNullOrEmpty(text) && text.All(char.IsAsciiDigit);
    }

    private static void Run(string program, params string[] arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo(program)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo);
            process?.WaitForExit(10000);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // The program does not exist. What it was needed for is checked by the caller.
        }
    }

    private void WriteFileHeader()
    {
        var header = new byte[24];

        BinaryPrimitives.WriteUInt32LittleEndian(header, 0xA1B2C3D4);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), 256 * 1024);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), LinkTypeUsbLinux);

        output.Write(header);
        output.Flush();
    }

    private void ReadLoop()
    {
        var header = new byte[HeaderSize];
        var record = new byte[16];

        try
        {
            while (true)
            {
                device.ReadExactly(header);

                // Fields of the kernel's header: time at 16 (seconds, 64 bit) and 24
                // (microseconds), length of the transfer at 32, length of the data that
                // follows at 36. The byte at 15 is 0 if data follows.
                var transferLength = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(32));
                var dataLength = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(36));

                if (dataLength > MaxDataSize)
                {
                    throw new InvalidDataException($"A packet claims {dataLength.ToString(CultureInfo.InvariantCulture)} bytes of data.");
                }

                var data = new byte[dataLength];
                device.ReadExactly(data);

                var hasData = header[15] == 0;
                var captured = HeaderSize + dataLength;
                var original = hasData ? HeaderSize + Math.Max(transferLength, dataLength) : captured;

                BinaryPrimitives.WriteUInt32LittleEndian(record, (uint)BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(16)));
                BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(24)));
                BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(8), captured);
                BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(12), original);

                lock (gate)
                {
                    if (stopped)
                    {
                        return;
                    }

                    output.Write(record);
                    output.Write(header);
                    output.Write(data);
                    output.Flush();
                    packets++;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ObjectDisposedException)
        {
            lock (gate)
            {
                if (!stopped)
                {
                    failure = $"{ex.GetType().Name}: {ex.Message}";
                }
            }
        }
    }

    private bool Control(uint request, int value)
    {
        try
        {
            return IoctlValue(device.SafeFileHandle, request, value) == 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    private long ReadLostPackets()
    {
        try
        {
            // Two numbers of 32 bits: packets waiting in the buffer, and after that the
            // packets dropped since the last call.
            var result = IoctlStats(device.SafeFileHandle, RequestStats, out var stats);

            return result == 0 ? (long)(stats >> 32) : -1;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ObjectDisposedException)
        {
            return -1;
        }
    }
}
