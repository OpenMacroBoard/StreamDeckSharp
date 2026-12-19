namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// The "Get Unit Information" report (0x08) of Elgato's main protocol.
/// </summary>
/// <param name="Rows">The number of rows. The Neo counts the row with its info screen too.</param>
/// <param name="Columns">The number of columns.</param>
/// <param name="KeyWidth">The width of a key image, in pixels.</param>
/// <param name="KeyHeight">The height of a key image, in pixels.</param>
/// <param name="ScreenWidth">The width of the screen behind the keys, in pixels.</param>
/// <param name="ScreenHeight">The height of the screen behind the keys, in pixels.</param>
/// <param name="WindowWidth">
/// The width of the screen that is not a key, or 0. Elgato does not document these two
/// values; the Stream Deck + (800 x 100) and the Neo (248 x 58) have them at offset 17.
/// </param>
/// <param name="WindowHeight">The height of the screen that is not a key, or 0.</param>
internal sealed record UnitInformation(int Rows, int Columns, int KeyWidth, int KeyHeight, int ScreenWidth, int ScreenHeight, int WindowWidth = 0, int WindowHeight = 0);
