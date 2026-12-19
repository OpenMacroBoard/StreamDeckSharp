namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// One feature report that was read from the device.
/// </summary>
internal sealed record FeatureReading(string ReportId, string Bytes, string Text, string Error);
