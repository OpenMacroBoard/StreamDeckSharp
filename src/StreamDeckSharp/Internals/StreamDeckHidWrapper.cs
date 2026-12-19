using HidSharp;
using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals.HidComDriver;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace StreamDeckSharp.Internals;

internal sealed class StreamDeckHidWrapper : IStreamDeckHid
{
    private readonly Lock hidStreamLock = new();
    private readonly string devicePath;

    /// <summary>
    /// Used to throttle write speed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Based on a hand full of speed measurements, it looks like that (at least)
    /// the classical stream deck (hardware revision 1) can't keep up with full USB 2.0 speed.
    /// </para>
    /// <para>
    /// For the other devices this limit is also active but probably not relevant,
    /// because in practice the speed is slower, because all other devices use
    /// JPEG instead of BMP and the Hid.Write probably also blocks as long as the device is busy.
    /// </para>
    /// <para>
    /// The limit was determined by the following measurements with a classical stream deck:</para>
    /// <para>
    /// write speed -> time between glitches<br/>
    /// 3.90 MiB/s -> 1.7s<br/>
    /// 3.68 MiB/s -> 3.7s<br/>
    /// 3.60 MiB/s -> 7.6s<br/>
    /// </para>
    /// <para>
    /// Based on the assumption, that the stream deck has a maximum speed at which data is processed,
    /// the following formular can be used:
    /// </para>
    /// <para>
    /// Measured speed ............ s<br/>
    /// Time between glitches ..... t<br/>
    /// Internal speed ............ x (to be calculated)<br/>
    /// Hardware buffer size ...... b (will be eliminated when solving for x)<br/>
    /// </para>
    /// <para>(s - x) * t = b</para>
    /// <para>(s1 - x) * t1 = (s2 - x) * t2</para>
    /// <para>
    /// When solved for x and evaluated with all the measured pairs, the calculated internal speed
    /// of the classical stream deck seems to be (almost exactly?) 3.50 MiB/s - A few tests indeed
    /// showed that limiting the speed below that value seems to prevent glitches.
    /// </para>
    /// <para>
    /// So long story short we set a limit of 3'200'000 bytes/s (~3.0 MiB/s)
    /// for all devices that can't keep up or I haven't had the chance to test on a
    /// particular Elgato Device (for example I don't own a StreamDeck Rev2) and for
    /// other devices that work as expected we set <see cref="double.PositiveInfinity"/> (unlimited).
    /// </para>
    /// </remarks>
    private readonly Throttle? throttle;

    private readonly IStreamDeckHidComDriver hardwareInfo;
    private HidStream? dStream;
    private byte[] readReportBuffer = null!;
    private HashSet<byte>? featureReportIds;

    public StreamDeckHidWrapper(HidDevice device, IStreamDeckHidComDriver hardwareInfo)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(hardwareInfo);

        this.hardwareInfo = hardwareInfo;

        if (hardwareInfo.BytesPerSecondLimit < double.PositiveInfinity)
        {
            throttle = new() { BytesPerSecondLimit = hardwareInfo.BytesPerSecondLimit };
        }

        devicePath = device.DevicePath;
        DeviceList.Local.Changed += Local_Changed;

        InitializeDeviceSettings(device);
        OpenConnection(device);
    }

    public event EventHandler<ConnectionEventArgs>? ConnectionStateChanged;
    public event EventHandler<ReportReceivedEventArgs>? ReportReceived;

    public int OutputReportLength { get; private set; }
    public int FeatureReportLength { get; private set; }

    public bool IsConnected => dStream != null;

    public void Dispose()
    {
        DisposeConnection();
    }

    public bool? HasFeatureReport(byte id)
    {
        return featureReportIds?.Contains(id);
    }

    public bool ReadFeatureData(byte id, out byte[] data)
    {
        // On Linux one byte more is read, see RemoveDoubledReportId.
        var offset = OperatingSystem.IsLinux() ? 1 : 0;

        data = new byte[FeatureReportLength + offset];
        data[0] = id;

        var targetStream = dStream;

        if (targetStream is null)
        {
            return false;
        }

        try
        {
            lock (hidStreamLock)
            {
                throttle?.MeasureAndBlock(data.Length);
                targetStream.GetFeature(data);

                if (offset > 0)
                {
                    data = RemoveDoubledReportId(data);
                }

                return true;
            }
        }
        catch (Exception ex) when (ex is TimeoutException or IOException)
        {
            DisposeConnection();
            return false;
        }
    }

    public bool WriteFeature(byte[] featureData)
    {
        if (featureData.Length != FeatureReportLength)
        {
            var resizedData = new byte[FeatureReportLength];
            var minLen = Math.Min(FeatureReportLength, featureData.Length);
            Array.Copy(featureData, 0, resizedData, 0, minLen);
            featureData = resizedData;
        }

        var targetStream = dStream;

        if (targetStream is null)
        {
            return false;
        }

        try
        {
            lock (hidStreamLock)
            {
                throttle?.MeasureAndBlock(featureData.Length);
                targetStream.SetFeature(featureData);
            }

            return true;
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            DisposeConnection();
            return false;
        }
    }

    public bool WriteReport(byte[] reportData)
    {
        var targetStream = dStream;

        if (targetStream is null)
        {
            return false;
        }

        try
        {
            lock (hidStreamLock)
            {
                throttle?.MeasureAndBlock(reportData.Length);
                targetStream.Write(reportData);
            }

            return true;
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            DisposeConnection();
            return false;
        }
    }

    /// <summary>
    /// Corrects a feature report that was read with HidSharp on Linux into a buffer that is
    /// one byte longer than the report.
    /// </summary>
    /// <remarks>
    /// <para>
    /// HidSharp 2.6.4 reads the report to the second byte of the buffer there, so the report ID
    /// is in the buffer twice and, with a buffer in the size of the report, the last byte of
    /// the report is missing (seen in recordings/20261218-180907-library-stream-deck-plus: the
    /// serial number started with the length byte of the report). The doubled report ID is
    /// what this looks for, so a version of HidSharp without that error keeps working: its
    /// report starts at the first byte and is returned as it is. Only a report whose first
    /// byte of data equals its report ID would be read wrong then, which none of the reports
    /// of the known devices is.
    /// </para>
    /// </remarks>
    /// <param name="buffer">The buffer that was given to HidSharp: the report ID and one byte more than the report has.</param>
    /// <returns>The report, starting with its report ID.</returns>
    internal static byte[] RemoveDoubledReportId(byte[] buffer)
    {
        var start = buffer.Length > 1 && buffer[1] == buffer[0] ? 1 : 0;
        return buffer.AsSpan(start, buffer.Length - 1).ToArray();
    }

    private static bool IsConnectionError(Exception ex)
    {
        if (ex is TimeoutException)
        {
            return true;
        }

        if (ex is IOException)
        {
            return true;
        }

        if (ex is ObjectDisposedException)
        {
            return true;
        }

        return false;
    }

    [Conditional("DEBUG")]
    private static void AssertLength(string kind, int found, int expected)
    {
        // An expected length of 0 says that nobody knows the length of this device yet.
        Debug.Assert(
            expected == 0 || found == expected,
            $"{kind} report length unexpected. Found: {found}. Expected: {expected}"
        );
    }

    private static HashSet<byte>? ReadFeatureReportIds(HidDevice device)
    {
        try
        {
            return [.. device.GetReportDescriptor().FeatureReports.Select(r => r.ReportID)];
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or NotImplementedException)
        {
            // Not every platform hands out the report descriptor.
#pragma warning disable AV1135 // Do not return null for strings, collections or tasks: null says "not known"
            return null;
#pragma warning restore AV1135
        }
    }

    private void OpenConnection(HidDevice device)
    {
        if (device == null)
        {
            return;
        }

        if (dStream != null)
        {
            return;
        }

        if (device.TryOpen(out var stream))
        {
            stream.ReadTimeout = Timeout.Infinite;
            dStream = stream;
            BeginWaitRead(stream);
            ConnectionStateChanged?.Invoke(this, new ConnectionEventArgs(true));
        }
    }

    private void Local_Changed(object? sender, DeviceListChangedEventArgs e)
    {
        RefreshConnection();
    }

    private void InitializeDeviceSettings(HidDevice device)
    {
        var inputReportLength = device.GetMaxInputReportLength();
        OutputReportLength = device.GetMaxOutputReportLength();
        FeatureReportLength = device.GetMaxFeatureReportLength();

        AssertLength("Output", OutputReportLength, hardwareInfo.ExpectedOutputReportLength);
        AssertLength("Feature", FeatureReportLength, hardwareInfo.ExpectedFeatureReportLength);
        AssertLength("Input", inputReportLength, hardwareInfo.ExpectedInputReportLength);

        readReportBuffer = new byte[OutputReportLength];
        featureReportIds = ReadFeatureReportIds(device);
    }

    private void RefreshConnection()
    {
        var device = DeviceList.Local
            .GetHidDevices()
            .FirstOrDefault(d => DevicePathIdentity.AreSameDevice(d.DevicePath, devicePath));

        var deviceFound = device != null;
        var deviceActive = dStream != null;

        if (deviceFound == deviceActive)
        {
            return;
        }

        if (!deviceFound)
        {
            DisposeConnection();
        }
        else
        {
            OpenConnection(device!);
        }
    }

    private void DisposeConnection()
    {
        var dStreamRefCopy = dStream;
        dStream = null;

        if (dStreamRefCopy is null)
        {
            return;
        }

        dStreamRefCopy.Dispose();
        ConnectionStateChanged?.Invoke(this, new ConnectionEventArgs(false));
    }

    private void BeginWaitRead(HidStream stream)
    {
        stream.BeginRead(readReportBuffer, 0, readReportBuffer.Length, new AsyncCallback(ReadReportCallback), stream);
    }

    private void ReadReportCallback(IAsyncResult ar)
    {
        var stream = ar.AsyncState as HidStream ?? throw new InvalidOperationException();

        try
        {
            if (dStream == null)
            {
                // connection already disposed
                return;
            }

            var res = stream.EndRead(ar);
            var data = new byte[res];
            Array.Copy(readReportBuffer, 0, data, 0, res);
            ReportReceived?.Invoke(this, new ReportReceivedEventArgs(data));
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            DisposeConnection();
            return;
        }

        BeginWaitRead(stream);
    }
}
