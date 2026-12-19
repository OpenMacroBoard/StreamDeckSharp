namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// One thing that was found out.
/// </summary>
/// <param name="Step">What was looked at.</param>
/// <param name="Result">What came out.</param>
/// <param name="Note">How that compares to what the device says about itself or to what the library assumes.</param>
internal sealed record Finding(string Step, string Result, string Note);
