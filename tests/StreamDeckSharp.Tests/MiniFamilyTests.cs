using AwesomeAssertions;
using StreamDeckSharp.Internals;
using System.Collections.Generic;
using System.Text;
using Xunit;

namespace StreamDeckSharp.Tests;

/// <summary>
/// The devices of the Mini family do not all talk the same way, and for some of them nobody
/// knows yet how they do (see doc/DeviceAssumptions.md). These tests say what the library
/// does until somebody finds out.
/// </summary>
public class MiniFamilyTests
{
    private static readonly UsbVendorProductPair FirstMini = new(UsbConstants.VendorIds.ElgatoSystemsGmbH, 0x0063);
    private static readonly UsbVendorProductPair Mini2022 = new(UsbConstants.VendorIds.ElgatoSystemsGmbH, 0x0090);
    private static readonly UsbVendorProductPair MiniDiscord = new(UsbConstants.VendorIds.ElgatoSystemsGmbH, 0x00B3);

    [Fact]
    public void ApplicationsFindAllMinisWithTheSameHardware()
    {
        Hardware.StreamDeckMini.UsbIds.Should().BeEquivalentTo([FirstMini, Mini2022, MiniDiscord]);

        foreach (var usbId in Hardware.StreamDeckMini.UsbIds)
        {
            var found = DeviceListExtensions.FindMatchingHardware(usbId, [Hardware.StreamDeckMini]);

            found.Should().NotBeNull();
            found.Keys.Should().BeSameAs(Hardware.StreamDeckMini.Internal().Keys);
        }
    }

    [Fact]
    public void OnlyTheFirstMiniHasShortReports()
    {
        var first = DeviceListExtensions.FindMatchingHardware(FirstMini, null);

        first.Should().BeSameAs(Hardware.StreamDeckMini);
        first.Driver.ExpectedFeatureReportLength.Should().Be(17);
        first.Driver.ExpectedInputReportLength.Should().Be(17);

        foreach (var usbId in new[] { Mini2022, MiniDiscord })
        {
            var newer = DeviceListExtensions.FindMatchingHardware(usbId, null);

            newer.DeviceName.Should().Be("Stream Deck Mini 2022");
            newer.Driver.ExpectedFeatureReportLength.Should().Be(32);
            newer.Driver.ExpectedInputReportLength.Should().Be(0, "nobody knows the length yet");
        }
    }

    /// <summary>
    /// Elgato documents the feature report 0xA1 for the firmware version of the Module 6,
    /// other software reads 0x04. The library reads the first of the two that the device
    /// says it has, and never one it says it does not have: that would end the connection.
    /// </summary>
    [Theory]
    [InlineData(true, true, 0xA1)]
    [InlineData(true, false, 0xA1)]
    [InlineData(false, true, 0x04)]
    [InlineData(null, null, 0xA1)]
    [InlineData(false, false, 0xA1)]
    public void Module6ReadsTheFirmwareVersionFromAReportTheDeviceHas(bool? hasDocumented, bool? hasOld, byte expectedId)
    {
        using var context = new StreamDeckHidTestContext(Hardware.StreamDeckModule6.Internal());

        context.Hid.KnownFeatureReports[0xA1] = hasDocumented;
        context.Hid.KnownFeatureReports[0x04] = hasOld;

        var report = new List<byte> { expectedId, 0, 0, 0, 0 };
        report.AddRange(Encoding.ASCII.GetBytes("3.00.001"));
        report.AddRange(new byte[32 - report.Count]);

        context.Hid.ReadFeatureResonseQueue.Enqueue((expectedId, true, report.ToArray()));

        context.Board.GetFirmwareVersion().Should().Be("3.00.001");
        context.Hid.ReadFeatureResonseQueue.Should().BeEmpty();
    }
}
