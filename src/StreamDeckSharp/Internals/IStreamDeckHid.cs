using OpenMacroBoard.SDK;
using System;

namespace StreamDeckSharp.Internals;

internal interface IStreamDeckHid
    : IDisposable
{
    event EventHandler<ReportReceivedEventArgs> ReportReceived;
    event EventHandler<ConnectionEventArgs> ConnectionStateChanged;

    bool IsConnected { get; }
    int OutputReportLength { get; }

    bool WriteFeature(byte[] featureData);
    bool WriteReport(byte[] reportData);
    bool ReadFeatureData(byte id, out byte[] data);

    /// <summary>
    /// Says whether the device has a feature report with this ID, without asking for the
    /// report: reading one the device does not have fails like a device that is gone.
    /// </summary>
    /// <returns>Null if the device does not tell which reports it has.</returns>
    bool? HasFeatureReport(byte id)
    {
        return null;
    }
}
