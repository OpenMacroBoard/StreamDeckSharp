namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// The "Get Unit Information" report (0x08) of Elgato's main protocol.
/// </summary>
internal sealed record UnitInformation(int Rows, int Columns, int KeyWidth, int KeyHeight, int ScreenWidth, int ScreenHeight);
