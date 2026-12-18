using AwesomeAssertions;
using StreamDeckSharp.Internals;
using Xunit;

namespace StreamDeckSharp.Tests;

public class DevicePathIdentityTests
{
    /// <summary>
    /// The paths of one Stream Deck + on Linux before and after it was unplugged and plugged
    /// in again at the same port (recordings/20261218-180907-library-stream-deck-plus).
    /// </summary>
    [Fact]
    public void LinuxPathsOfAReconnectedDeviceAreTheSameDevice()
    {
        const string before = "/sys/devices/pci0000:00/0000:00:14.0/usb3/3-4/3-4:1.0/0003:0FD9:0084.004A/hidraw/hidraw4";
        const string after = "/sys/devices/pci0000:00/0000:00:14.0/usb3/3-4/3-4:1.0/0003:0FD9:0084.004D/hidraw/hidraw5";

        DevicePathIdentity.AreSameDevice(before, after).Should().BeTrue();
        DevicePathIdentity.Of(before).Should().Be("/sys/devices/pci0000:00/0000:00:14.0/usb3/3-4/3-4:1.0/0003:0FD9:0084");
    }

    [Fact]
    public void LinuxPathsOfOtherPortsOrProductsAreOtherDevices()
    {
        const string device = "/sys/devices/pci0000:00/0000:00:14.0/usb3/3-4/3-4:1.0/0003:0FD9:0084.004A/hidraw/hidraw4";
        const string otherPort = "/sys/devices/pci0000:00/0000:00:14.0/usb3/3-5/3-5:1.0/0003:0FD9:0084.004A/hidraw/hidraw4";
        const string otherProduct = "/sys/devices/pci0000:00/0000:00:14.0/usb3/3-4/3-4:1.0/0003:0FD9:0080.004A/hidraw/hidraw4";

        DevicePathIdentity.AreSameDevice(device, otherPort).Should().BeFalse();
        DevicePathIdentity.AreSameDevice(device, otherProduct).Should().BeFalse();
    }

    [Theory]
    [InlineData(@"\\?\hid#vid_0fd9&pid_0084#7&2a7e1e2c&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}")]
    [InlineData("IOService:/AppleACPIPlatformExpert/PCI0@0/XHC1@14/Stream Deck@14100000/IOUSBHostHIDDevice@14100000,0")]
    [InlineData("")]
    public void PathsOfOtherSystemsStayAsTheyAre(string path)
    {
        DevicePathIdentity.Of(path).Should().Be(path);
    }
}
