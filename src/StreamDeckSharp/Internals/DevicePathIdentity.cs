using System.Text.RegularExpressions;

namespace StreamDeckSharp.Internals;

/// <summary>
/// Tells whether two device paths are the same device, also after it was unplugged and
/// plugged in again.
/// </summary>
/// <remarks>
/// <para>
/// On Windows and macOS the path of a device stays the same. On Linux it is a path in sysfs like
/// <c>/sys/devices/pci0000:00/0000:00:14.0/usb3/3-4/3-4:1.0/0003:0FD9:0084.004A/hidraw/hidraw4</c>:
/// the four digits after the product ID count every HID device the kernel has seen since it
/// started, and the number of the hidraw node can change too. Both are new after a reconnect
/// (seen in recordings/20261218-180907-library-stream-deck-plus, where the device came back
/// and was not recognized). What stays is the USB port, the interface and the vendor and
/// product ID, so that is the identity there.
/// </para>
/// </remarks>
internal static partial class DevicePathIdentity
{
    /// <summary>
    /// Returns the part of a device path that stays the same when the device is plugged in
    /// again at the same port. Paths of other systems are returned unchanged.
    /// </summary>
    public static string Of(string devicePath)
    {
        var match = LinuxHidrawPath().Match(devicePath);
        return match.Success ? match.Groups[1].Value : devicePath;
    }

    /// <summary>
    /// Returns whether two device paths belong to the same device.
    /// </summary>
    public static bool AreSameDevice(string devicePath, string otherDevicePath)
    {
        return Of(devicePath) == Of(otherDevicePath);
    }

    [GeneratedRegex(@"^(/sys/.*/[0-9A-Fa-f]{4}:[0-9A-Fa-f]{4}:[0-9A-Fa-f]{4})\.[0-9A-Fa-f]{4}/hidraw/hidraw[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex LinuxHidrawPath();
}
