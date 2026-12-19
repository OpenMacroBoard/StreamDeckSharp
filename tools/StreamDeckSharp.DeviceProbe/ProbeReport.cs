using System.Collections.Generic;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// Everything a run found out. It is written as a file for people and as a file for programs.
/// </summary>
internal sealed class ProbeReport
{
    public string Tool { get; set; } = string.Empty;
    public string StartedUtc { get; set; } = string.Empty;
    public string OperatingSystem { get; set; } = string.Empty;
    public DeviceFacts Facts { get; set; } = new();
    public List<Finding> Findings { get; } = [];

    /// <summary>
    /// Gets or sets why the run ended before all steps were done, or an empty text.
    /// </summary>
    public string Problem { get; set; } = string.Empty;

    /// <summary>
    /// Gets the input reports that were not key reports: dials, touches and whatever else the device sent.
    /// </summary>
    public List<string> OtherInputReports { get; } = [];
}
