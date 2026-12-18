using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals;
using StreamDeckSharp.Internals.HidComDriver;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

using static StreamDeckSharp.UsbConstants;

#pragma warning disable AV1710 // Member name includes the name of its containing type

namespace StreamDeckSharp;

/// <summary>
/// Details about different StreamDeck Hardware
/// </summary>
public static class Hardware
{
    private static readonly ConcurrentDictionary<UsbVendorProductPair, UsbHardwareIdAndDriver> RegisteredHardware = new();

    static Hardware()
    {
        // .-------------.
        // | Stream Deck |
        // '-------------'

        var streamDeckKeys = new GridKeyLayout(5, 3, 72, 30);

        StreamDeck =
            RegisterNewHardwareInternal(
                "Stream Deck",
                streamDeckKeys,
                new HidComDriverStreamDeck()
                {
                    // Limit of 3'200'000 bytes/s (~3.0 MiB/s)
                    // because without that limit glitches will happen on fast writes.
                    BytesPerSecondLimit = 3_200_000,
                    KeyImageSize = 72,
                },
                ElgatoUsbId(0x0060)
            );

        var streamDeckKeysNew = new GridKeyLayout(5, 3, 72, 32);

        StreamDeckMK2 =
            RegisterNewHardwareInternal(
                "Stream Deck MK.2",
                streamDeckKeysNew,
                new HidComDriverStreamDeckJpeg()
                {
                    // Limit of 1'500'000 bytes/s (~1.5 MB/s),
                    // because ImageGlitchTest.Rainbow has glitches with higher speeds
                    BytesPerSecondLimit = 1_500_000,
                    KeyImageSize = 72,
                },
                ElgatoUsbId(0x0080),
                ElgatoUsbId(0x00a5), // MK.2 with scissor keys
                ElgatoUsbId(0x00b9) // 15-key module
            );

        StreamDeckRev2 =
            RegisterNewHardwareInternal(
                "Stream Deck Rev2",
                streamDeckKeysNew,
                new HidComDriverStreamDeckJpeg()
                {
                    // Limit of 3'200'000 bytes/s (~3.0 MiB/s) just to be safe,
                    // because I don't own a StreamDeck Rev2 to test it.
                    BytesPerSecondLimit = 3_200_000,
                    KeyImageSize = 72,
                },
                ElgatoUsbId(0x006d)
            );

        // .----------------.
        // | Stream Deck XL |
        // '----------------'

        StreamDeckXL =
            RegisterNewHardwareInternal(
                "Stream Deck XL",
                new GridKeyLayout(8, 4, 96, 38),
                new HidComDriverStreamDeckJpeg()
                {
                    KeyImageSize = 96,
                },
                ElgatoUsbId(0x006c),
                ElgatoUsbId(0x008f),
                ElgatoUsbId(0x00ba)
            );

        // .------------------.
        // | Stream Deck Mini |
        // '------------------'

        StreamDeckMini =
            RegisterNewHardwareInternal(
                "Stream Deck Mini",
                new GridKeyLayout(3, 2, 80, 32),
                new HidComDriverStreamDeckMini()
                {
                    KeyImageSize = 80,
                },
                ElgatoUsbId(0x0063),
                ElgatoUsbId(0x0090),
                ElgatoUsbId(0x00b3) // Discord edition
            );

        // The 6-key module looks like a Mini to applications, but reports its firmware
        // version differently and uses longer feature and input reports.
        StreamDeckModule6 =
            RegisterNewHardwareInternal(
                "Stream Deck Module 6",
                new GridKeyLayout(3, 2, 80, 32),
                new HidComDriverStreamDeckMini()
                {
                    KeyImageSize = 80,
                    FirmwareVersionFeatureId = 0xA1,
                    ExpectedFeatureReportLength = 32,
                    ExpectedInputReportLength = 65,
                },
                ElgatoUsbId(0x00b8)
            );

        // The devices below were implemented from Elgato's HID documentation
        // (https://docs.elgato.com/streamdeck/hid/). Only the Stream Deck + was checked with
        // a device since (see doc/DeviceDetails.md and the folder recordings). Positions and
        // gaps are estimates for all of them, and the transfer speed is limited to be safe.

        // .-----------------.
        // | Stream Deck Neo |
        // '-----------------'

        // One 480 x 320 panel: two rows of keys, below them the info screen between
        // the two touch sensors.
        StreamDeckNeo =
            RegisterNewHardwareInternal(
                "Stream Deck Neo",
                new GridKeyLayout(4, 2, 96, 32),
                new HidComDriverStreamDeckJpeg()
                {
                    BytesPerSecondLimit = 1_500_000,
                    KeyImageSize = 96,
                    WindowArea = new OmbRectangle(116, 243, 248, 58),
                    WindowUpdate = WindowUpdateCommand.FullWindow,
                    SensorAreas =
                    [
                        new OmbRectangle(0, 243, 96, 58),
                        new OmbRectangle(384, 243, 96, 58),
                    ],
                    FirstSensorIndex = 8,
                },
                ElgatoUsbId(0x009a)
            );

        // .---------------.
        // | Stream Deck + |
        // '---------------'

        StreamDeckPlus =
            RegisterNewHardwareInternal(
                "Stream Deck +",
                new GridKeyLayout(4, 2, 120, 107),
                new HidComDriverStreamDeckJpeg()
                {
                    BytesPerSecondLimit = 1_500_000,
                    KeyImageSize = 120,
                    Rotation = ImageRotation.None,
                    WindowArea = new OmbRectangle(0, 380, 800, 100),
                    WindowUpdate = WindowUpdateCommand.PartialWindow,
                    WindowHasTouch = true,
                    DialAreas = CreateDialRow(4, 60, 227, 510, 100),
                },
                ElgatoUsbId(0x0084)
            );

        // .------------------.
        // | Stream Deck + XL |
        // '------------------'

        StreamDeckPlusXL =
            RegisterNewHardwareInternal(
                "Stream Deck + XL",
                new GridKeyLayout(9, 4, 112, 34),
                new HidComDriverStreamDeckJpeg()
                {
                    BytesPerSecondLimit = 1_500_000,
                    KeyImageSize = 112,
                    Rotation = ImageRotation.Rotate270,
                    WindowArea = new OmbRectangle(40, 600, 1200, 100),
                    WindowUpdate = WindowUpdateCommand.PartialWindow,
                    WindowHasTouch = true,
                    DialAreas = CreateDialRow(6, 140, 200, 730, 100),
                },
                ElgatoUsbId(0x00c6)
            );
    }

    /// <summary>
    /// Details about the classic Stream Deck
    /// </summary>
    public static IUsbHidHardware StreamDeck { get; }

    /// <summary>
    /// Details about the updated Stream Deck MK.2
    /// </summary>
    public static IUsbHidHardware StreamDeckMK2 { get; }

    /// <summary>
    /// Details about the classic Stream Deck Rev 2
    /// </summary>
    public static IUsbHidHardware StreamDeckRev2 { get; }

    /// <summary>
    /// Details about the Stream Deck XL
    /// </summary>
    public static IUsbHidHardware StreamDeckXL { get; }

    /// <summary>
    /// Details about the Stream Deck Mini
    /// </summary>
    public static IUsbHidHardware StreamDeckMini { get; }

    /// <summary>
    /// Details about the Stream Deck Module 6 (the 6-key module)
    /// </summary>
    public static IUsbHidHardware StreamDeckModule6 { get; }

    /// <summary>
    /// Details about the Stream Deck Neo: keys, an info screen and two touch sensors.
    /// </summary>
    public static IUsbHidHardware StreamDeckNeo { get; }

    /// <summary>
    /// Details about the Stream Deck +: keys, a touch strip and four dials.
    /// </summary>
    public static IUsbHidHardware StreamDeckPlus { get; }

    /// <summary>
    /// Details about the Stream Deck + XL: keys, a touch strip and six dials.
    /// </summary>
    public static IUsbHidHardware StreamDeckPlusXL { get; }

    /// <summary>
    /// This method registers a new (currently unknown to this library) hardware driver.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This method can be used if a new stream deck hardware is released to the market and
    /// the library currently doesn't have support for that new device. In the past a new device
    /// was often pretty similar to an existing device so with this method a tech-savvy person
    /// can register that new device.
    /// </para>
    /// <para>
    /// This feature is a bit "low-level", just take a look at the source code
    /// if you are not sure what to do.
    /// </para>
    /// </remarks>
    /// <param name="usbId">The USB vendor and product ID.</param>
    /// <param name="deviceName">A human readable name of the device.</param>
    /// <param name="keyLayout">The key layout of the device.</param>
    /// <param name="driver">The code that is used to communicate to the device.</param>
    /// <returns>
    /// Returns a description of the device that can be used to open that device with
    /// <see cref="StreamDeck.OpenDevice(IUsbHidHardware[])"/> or
    /// <see cref="StreamDeck.EnumerateDevices(IUsbHidHardware[])"/>.
    /// </returns>
    public static IUsbHidHardware RegisterNewHardware(
        UsbVendorProductPair usbId,
        string deviceName,
        GridKeyLayout keyLayout,
        IStreamDeckHidComDriver driver
    )
    {
        return RegisterNewHardwareInternal(
            deviceName,
            keyLayout,
            driver,
            usbId
        );
    }

    internal static UsbHardwareIdAndDriver RegisterNewHardwareInternal(
        string deviceName,
        GridKeyLayout keyLayout,
        IStreamDeckHidComDriver driver,
        params UsbVendorProductPair[] usbIds
    )
    {
        var internalReference = new UsbHardwareIdAndDriver(
            usbIds.ToList(),
            deviceName,
            keyLayout,
            driver
        );

        foreach (var id in usbIds)
        {
            RegisteredHardware.AddOrUpdate(id, internalReference, (_, _) => internalReference);
        }

        return internalReference;
    }

    internal static IEnumerable<UsbHardwareIdAndDriver> GetInternalStreamDeckHardwareInfos()
    {
        return RegisteredHardware.Values.Distinct().ToList();
    }

    internal static UsbHardwareIdAndDriver? GetInternalHardwareInfos(UsbVendorProductPair usbId)
    {
        if (RegisteredHardware.TryGetValue(usbId, out var hardwareInfo))
        {
            return hardwareInfo;
        }

        return null;
    }

    /// <summary>
    /// A row of dials: the centers are <paramref name="distance"/> apart, starting at <paramref name="firstCenterX"/>.
    /// </summary>
    private static OmbRectangle[] CreateDialRow(int count, int firstCenterX, int distance, int top, int size)
    {
        var dials = new OmbRectangle[count];

        for (var i = 0; i < count; i++)
        {
            dials[i] = new OmbRectangle(firstCenterX + (i * distance) - (size / 2), top, size, size);
        }

        return dials;
    }
}
