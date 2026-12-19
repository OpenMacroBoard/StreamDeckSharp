using OpenMacroBoard.SDK;
using System;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// The device that is probed. The probe itself never talks to USB, so it can be tried out
/// with a device that only exists in a test.
/// </summary>
internal interface IProbeTarget : IDisposable
{
    /// <summary>
    /// Gets why the last write did not work.
    /// </summary>
    string LastError { get; }

    /// <summary>
    /// Reads what the operating system knows about the device. Nothing is asked of the device itself.
    /// </summary>
    /// <param name="includeSerialNumber">False to leave out everything that has the serial number of the device.</param>
    DeviceFacts ReadFacts(bool includeSerialNumber);

    /// <summary>
    /// Reads feature reports from the device and adds them to the facts. Reports that are
    /// already there are not read again.
    /// </summary>
    /// <param name="facts">The facts to add to.</param>
    /// <param name="includeSerialNumber">False to leave out everything that has the serial number of the device.</param>
    /// <param name="onlyUnitInformation">True to read nothing but the documented "Get Unit Information" report (0x08).</param>
    void ReadFeatureReports(DeviceFacts facts, bool includeSerialNumber, bool onlyUnitInformation);

    /// <summary>
    /// Waits for an input report of the device, as its bytes.
    /// </summary>
    /// <returns>False if the device sent nothing in that time.</returns>
    bool TryReadInput(TimeSpan timeout, out byte[] report);

    /// <summary>
    /// Sends an output report.
    /// </summary>
    /// <returns>False if the device or the operating system did not take it.</returns>
    bool Write(byte[] report);

    /// <summary>
    /// Sends a feature report. It is made as long as the feature reports of the device are.
    /// </summary>
    /// <returns>False if the device or the operating system did not take it.</returns>
    bool WriteFeature(byte[] report);

    /// <summary>
    /// Opens the device the way an application does, if the library knows it.
    /// Disposing the board shows the logo of the device.
    /// </summary>
    IMacroBoard? OpenWithLibrary();
}
