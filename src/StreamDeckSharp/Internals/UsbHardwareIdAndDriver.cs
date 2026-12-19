using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals.HidComDriver;
using System.Collections.Generic;

#pragma warning disable AV1000 // Type name contains the word 'and', which suggests it has multiple purposes

namespace StreamDeckSharp.Internals;

internal sealed class UsbHardwareIdAndDriver : IUsbHidHardware
{
    private readonly List<UsbVendorProductPair> usbIds;

    public UsbHardwareIdAndDriver(
        IReadOnlyList<UsbVendorProductPair> usbIds,
        string deviceName,
        GridKeyLayout keys,
        IStreamDeckHidComDriver driver
    )
    {
        this.usbIds = [.. usbIds];
        DeviceName = deviceName;
        Keys = keys;
        Driver = driver;
        Layout = driver.CreateLayout(keys);
    }

    public IReadOnlyList<UsbVendorProductPair> UsbIds => usbIds;
    public string DeviceName { get; }
    public GridKeyLayout Keys { get; }
    public IStreamDeckHidComDriver Driver { get; }

    /// <summary>
    /// Everything the device has. Internal, so the snapshots of the hardware stay small.
    /// </summary>
    internal BoardLayout Layout { get; }

    /// <summary>
    /// Adds the product IDs of a variant: a device that is this hardware for applications,
    /// but is registered with a driver of its own (see <see cref="Hardware.RegisterVariantInternal"/>).
    /// </summary>
    internal void AddVariantUsbIds(IEnumerable<UsbVendorProductPair> variantUsbIds)
    {
        usbIds.AddRange(variantUsbIds);
    }
}
