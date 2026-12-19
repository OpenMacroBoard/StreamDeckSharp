namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// Where the states of the keys are in an input report.
/// </summary>
/// <param name="Offset">The index of the byte of the first key.</param>
/// <param name="Count">The number of bytes that are keys (or other buttons).</param>
/// <param name="HasCommandByte">
/// True for reports in the style of Elgato's main protocol: the second byte says what the report is
/// (0 = keys), and the two bytes after it how many bytes follow.
/// </param>
internal sealed record InputFormat(int Offset, int Count, bool HasCommandByte);
