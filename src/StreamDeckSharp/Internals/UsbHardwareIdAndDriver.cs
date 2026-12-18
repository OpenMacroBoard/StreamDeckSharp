using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals.HidComDriver;
using System.Collections.Generic;

#pragma warning disable AV1000 // Type name contains the word 'and', which suggests it has multiple purposes

namespace StreamDeckSharp.Internals;

internal sealed class UsbHardwareIdAndDriver : IUsbHidHardware
{
    public UsbHardwareIdAndDriver(
        IReadOnlyList<UsbVendorProductPair> usbIds,
        string deviceName,
        GridKeyLayout keys,
        IStreamDeckHidComDriver driver
    )
    {
        UsbIds = usbIds;
        DeviceName = deviceName;
        Keys = keys;
        Driver = driver;
        Layout = driver.CreateLayout(keys);
    }

    public IReadOnlyList<UsbVendorProductPair> UsbIds { get; }
    public string DeviceName { get; }
    public GridKeyLayout Keys { get; }
    public IStreamDeckHidComDriver Driver { get; }

    /// <summary>
    /// Everything the device has. Internal, so the snapshots of the hardware stay small.
    /// </summary>
    internal BoardLayout Layout { get; }
}
