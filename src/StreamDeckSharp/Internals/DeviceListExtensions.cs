using HidSharp;
using OpenMacroBoard.SDK.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace StreamDeckSharp.Internals;

internal static class DeviceListExtensions
{
    public static IEnumerable<StreamDeckDeviceReference> GetStreamDecks(
        this DeviceList deviceList,
        StreamDeckOptions options,
        params IUsbHidHardware[]? hardware
    )
    {
        ArgumentNullException.ThrowIfNull(deviceList);

        return deviceList
            .GetHidDevices()
            .SelectWhere(device =>
            {
                var usbId = new UsbVendorProductPair(device.VendorID, device.ProductID);
                var hardwareInfo = FindMatchingHardware(usbId, hardware);
                var success = hardwareInfo is not null;
                var value = success ? new { HardwareInfo = hardwareInfo!, Device = device } : default!;

                return (success, value);
            })
            .Select(i => new StreamDeckDeviceReference(
                i.Device.DevicePath,
                i.HardwareInfo.DeviceName,
                i.HardwareInfo.Keys,
                options
            ));
    }

    /// <summary>
    /// Looks up the hardware information for a HID device with the given USB ids.
    /// </summary>
    /// <returns>
    /// Returns null if the device is not a known Stream Deck (most HID devices of a computer
    /// are something else, for example a mouse or a keyboard), or if it is not one of the
    /// given <paramref name="hardware"/> types. Without hardware types every known device matches.
    /// </returns>
    internal static UsbHardwareIdAndDriver? FindMatchingHardware(
        UsbVendorProductPair usbId,
        IUsbHidHardware[]? hardware
    )
    {
        var hardwareInfo = Hardware.GetInternalHardwareInfos(usbId);

        if (hardwareInfo is null)
        {
            return null;
        }

        if (hardware is null || hardware.Length < 1)
        {
            return hardwareInfo;
        }

        return hardware.Any(h => h.UsbIds.Contains(usbId)) ? hardwareInfo : null;
    }
}
