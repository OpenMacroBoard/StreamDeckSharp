namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// A color.
/// </summary>
internal readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Black => new(0, 0, 0);
    public static Rgb White => new(255, 255, 255);
    public static Rgb Red => new(255, 0, 0);
    public static Rgb Green => new(0, 255, 0);
    public static Rgb Blue => new(0, 0, 255);
    public static Rgb DarkGreen => new(0, 110, 0);
    public static Rgb DarkRed => new(150, 0, 0);
    public static Rgb DarkBlue => new(0, 40, 150);
    public static Rgb Gray => new(70, 70, 70);
}
