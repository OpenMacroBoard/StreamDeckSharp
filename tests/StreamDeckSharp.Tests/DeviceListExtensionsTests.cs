using AwesomeAssertions;
using StreamDeckSharp.Internals;
using Xunit;

namespace StreamDeckSharp.Tests;

public class DeviceListExtensionsTests
{
    /// <summary>
    /// A HID device that is not a Stream Deck (here: a Microsoft mouse) must be skipped
    /// when the devices are enumerated, and not end the enumeration with an exception.
    /// </summary>
    [Fact]
    public void UnknownHidDeviceIsSkipped()
    {
        var mouse = new UsbVendorProductPair(1118, 1569);

        DeviceListExtensions.FindMatchingHardware(mouse, null).Should().BeNull();
        DeviceListExtensions.FindMatchingHardware(mouse, []).Should().BeNull();
        DeviceListExtensions.FindMatchingHardware(mouse, [Hardware.StreamDeckXL]).Should().BeNull();
    }

    [Fact]
    public void KnownDeviceIsFoundWithoutHardwareFilter()
    {
        var xl = Hardware.StreamDeckXL.Internal();

        foreach (var usbId in xl.UsbIds)
        {
            DeviceListExtensions.FindMatchingHardware(usbId, null).Should().BeSameAs(xl);
            DeviceListExtensions.FindMatchingHardware(usbId, []).Should().BeSameAs(xl);
        }
    }

    [Fact]
    public void HardwareFilterIsApplied()
    {
        var xl = Hardware.StreamDeckXL.Internal();
        var usbId = xl.UsbIds[0];

        DeviceListExtensions.FindMatchingHardware(usbId, [Hardware.StreamDeckMini, Hardware.StreamDeckXL]).Should().BeSameAs(xl);
        DeviceListExtensions.FindMatchingHardware(usbId, [Hardware.StreamDeckMini]).Should().BeNull();
    }
}
