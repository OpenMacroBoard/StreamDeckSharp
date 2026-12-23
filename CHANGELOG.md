# Changelog
All notable changes to this project will be documented in this file.
I'm trying to keep it up to date, but I'm a lazy bastard - when in doubt - check out the commit log ;-)

## [Unreleased]
### Added
- `StreamDeckOptions`: options for opening devices. `JpegEncoder` sets the JPEG encoder for devices that expect JPEG images (default: the built-in `OmbJpegEncoder` of `OpenMacroBoard.SDK`), `UseWriteCache` replaces the `useWriteCache` flags.
- Overloads that take `StreamDeckOptions`: `StreamDeck.OpenDevice`, `StreamDeck.EnumerateDevices` and the constructor of `StreamDeckListener`.
- Devices with more than keys, through the new members of `IMacroBoard` (`Displays`, `Buttons`, `Dials`, `TouchSurfaces`, `SetDisplayBitmap`, `ButtonStateChanged`, `DialRotated`, `Touched`; see the changelog of `OpenMacroBoard.SDK`). `Keys`, `SetKeyBitmap` and `KeyStateChanged` work as before on every device.
- `Hardware.StreamDeckPlus` (Stream Deck +): 4 x 2 keys, touch strip (display and touch surface, 800 x 100), 4 dials that can be pushed. Implemented from Elgato's [Stream Deck HID API](https://docs.elgato.com/streamdeck/hid/) documentation and then checked with a real device (FW 2.0.3.1) on Windows and Linux: keys, key images, touch strip image, brightness, logo, dials (turn and push, 30 steps for a full turn), taps, long presses and swipes. The positions of its parts on the board (`Area`) and the gaps between the keys (99 pixels between columns, 40 between rows) are from the diagram of the documentation; the positions of the dials are estimates.
- `Hardware.StreamDeckNeo` (Stream Deck Neo): 4 x 2 keys, info screen (display, 248 x 58), 2 touch sensors (buttons, each with a light that is a display of one pixel). Implemented from the same documentation and then looked at with a real device (FW 1.00.013) and the DeviceProbe tool on Windows: keys, key images, brightness, logo, the image of the info screen, the touch sensors and their lights, and the gaps between the keys (30 pixels). Not measured: where the info screen is on the board (`Area`, from the diagram of the documentation).
- `Hardware.StreamDeckPlusXL` (Stream Deck + XL): 9 x 4 keys, touch strip (1200 x 100), 6 dials that can be pushed. Implemented from the same documentation and not tested by the maintainer, who does not have the device. A user reported that it works with `11.0.0-beta.3`: the device is found, keys, dials and touch strip work ([#75](https://github.com/OpenMacroBoard/StreamDeckSharp/issues/75)). The positions of its parts on the board (`Area`) and the gaps between the keys are from the diagram of the documentation; the positions of the dials are estimates. The number of steps the dials report for a full turn (30) is not from the documentation; it was measured on the Stream Deck + and is assumed for the Stream Deck + XL.
- `Hardware.StreamDeckModule6` (Stream Deck Module 6): 3 x 2 keys. **Implemented from the same documentation and not yet tested with real hardware.** Please report on GitHub whether it works for you.
- What was checked with real devices and what is still an assumption is listed in [doc/DeviceDetails.md](doc/DeviceDetails.md). The folder `recordings` has the USB traffic of those checks, what was learned from it is in tests with the bytes in them (`RecordedDeviceTests`), and `tools/StreamDeckSharp.CaptureTool` shows what is in a recording. What the code assumes beyond or against the documentation, and how to find out with a device, is in [doc/DeviceAssumptions.md](doc/DeviceAssumptions.md).
- `tools/StreamDeckSharp.DeviceProbe`: a program that finds out how a device works (keys, image format, size and orientation, brightness, other screens and inputs, gaps between keys) with questions that are answered on the device, and writes a report. It needs no special rights. For devices the library does not know yet and to check the ones nobody tried.
- New USB product IDs for known devices, from the same documentation (also untested): Stream Deck MK.2 with scissor keys (`0x00A5`), Stream Deck Module 15 (`0x00B9`), both as `Hardware.StreamDeckMK2`; Stream Deck Mini "Discord edition" (`0x00B3`) as `Hardware.StreamDeckMini`.

### Changed
- The Stream Deck Mini 2022 (`0x0090`) and the Mini "Discord edition" (`0x00B3`) have the device name "Stream Deck Mini 2022" and are expected to have feature reports of 32 bytes, as Elgato documents them; the first Mini (`0x0063`) keeps its 17 bytes. `Hardware.StreamDeckMini` finds all three as before. The Stream Deck Module 6 reads its firmware version from the feature report `0x04` if the device does not have the documented `0xA1` (new `IStreamDeckHidComDriver.FirmwareVersionFallbackFeatureIds`, with a default implementation).
- StreamDeckSharp no longer depends on ImageSharp, directly or through `OpenMacroBoard.SDK`. Scaling, rotating and encoding (BMP and JPEG) are done with the dependency-free code of `OpenMacroBoard.SDK`. If your project used ImageSharp only because StreamDeckSharp brought it in, reference it yourself now. See [Migrating from the ImageSharp based API](doc/migrating-from-imagesharp.md).
- Key bitmaps that do not have the key size of the device are scaled with a different algorithm than before, so their pixels can differ slightly. Bitmaps that already have the key size are sent unchanged, as before.
- `SetKeyBitmap` throws `ArgumentOutOfRangeException` for a key ID the device does not have, before anything is sent. Before, the exception came from the key mapping and its type depended on the device.
- **Breaking** (only for custom HID drivers): `IStreamDeckHidComDriver` has new members (`CreateLayout`, `ReadInputReport`, `GenerateDisplayPayload`, `GetDisplayMessages`). They have default implementations for devices that only have keys, so existing drivers keep compiling. `HidComDriverStreamDeckJpeg` has new settings for rotation, window, sensors and dials.
- **Breaking** (only for custom HID drivers): `IStreamDeckHidComDriver.GeneratePayload` now takes a `KeyBitmap` and an `IJpegEncoder` instead of an ImageSharp image. To migrate, scale and rotate with the new `KeyBitmap` extension methods (`Resize`, `Rotate180`, ...) and encode with the given encoder. The helper class `HidComDriverExtensions` was removed.

- **Breaking** (only for users of internals): the HID driver types (`IStreamDeckHidComDriver`, `HidComDriverStreamDeck`, `HidComDriverStreamDeckJpeg`, `HidComDriverStreamDeckMini`) moved from the namespace `StreamDeckSharp.Internals` to `StreamDeckSharp.Internals.HidComDriver`. This also changes the parameter type of `Hardware.RegisterNewHardware`. To migrate, add `using StreamDeckSharp.Internals.HidComDriver;`.
- **Breaking** (only for users of internals): the public types in `StreamDeckSharp.Internals.HidComDriver` (the HID drivers and key mappers, used with `Hardware.RegisterNewHardware`) are marked with `[Experimental("OMB0001")]`. They stay public, but are not covered by semantic versioning and can change in any release. Code that uses them no longer compiles until you opt in, with `<NoWarn>$(NoWarn);OMB0001</NoWarn>` in the project file or `#pragma warning disable OMB0001` in the source file.

### Fixed
- Stream Deck XL: the gaps between the keys are 32 pixels between columns and 39 between rows (were 38 and 38). Measured on a device with the DeviceProbe tool; Elgato's diagram says the same. `DrawFullScreenBitmap` cuts a picture at other places now.
- Stream Deck MK.2 and Rev2: the gap between the keys is 25 pixels (was 32). Measured on an MK.2 with the DeviceProbe tool; Elgato's diagram says the same for both.
- Stream Deck (original): the gap between the keys is 25 pixels (was 30). Measured by eye on a device with the DeviceProbe tool, good to about 2 pixels.
- Stream Deck Mini (all kinds) and Module 6: the gap between the keys is 28 pixels (was 32), as in Elgato's diagram. Measured by eye on a first Mini with the DeviceProbe tool: 27 and 29, good to about 2 pixels.
- Linux: `GetSerialNumber` and `GetFirmwareVersion` returned one wrong character in front of the text (for example `"\fEL18L1A06104"`), and the last byte of the report was missing. HidSharp (2.6.4) reads feature reports one byte too late there. The library now corrects that when it sees it, so it keeps working with a HidSharp that reads correctly.
- Linux: a device that was unplugged and plugged in again was not recognized. An open board stayed disconnected, and `StreamDeckListener` reported the device as a new one. The device path of Linux contains a counter that changes with every connect; devices are now recognized by their USB port, interface, vendor and product ID there. `StreamDeckDeviceReference` compares the same way.
- `StreamDeck.OpenDevice(bool useWriteCache, params IUsbHidHardware[] hardware)` ignored `useWriteCache` and always used the write cache.
- Finding devices (`StreamDeck.EnumerateDevices`, `StreamDeck.OpenDevice`, `StreamDeckListener`) threw `InvalidOperationException` ("Hardware information lookup failed.") as soon as the computer had any HID device that is not a Stream Deck, for example a mouse. Such devices are skipped again. The bug was in `v11.0-beta.1`, not in `v10.0` ([#77](https://github.com/OpenMacroBoard/StreamDeckSharp/issues/77)).
- `StreamDeck.OpenDevice(string devicePath, ...)` and `StreamDeckDeviceReference.Open()` threw `InvalidOperationException` ("Sequence contains no matching element") when the device was not connected (any more). They now throw `StreamDeckNotFoundException`, as documented.

## [v5.0.0-preview] - 2023-08-01
Again another preview because I'm pretty busy right now.
- Restructure how the HID communication is abstracted internally. This is useful for consumers when Elgato releases new hardware that can be controlled with the same software. The user of the library can now register new devices with existing "HID drivers" (for example if a Stream Deck MK.3 is released)
- `KeyBitmap.FromBgr24Array` was moved to `KeyBitmap.Create.FromBgr24Array`
- More HID Verification Tests
- Tested with real hardware
  - Stream Deck XL (FW v1.01.000)
  - Stream Deck Mini (FW v2.03.001)
  - Stream Deck (FW v1.0.191203)
  - Stream Deck MK.2 (FW v1.01.001)
    - Saw visual glitches in ImageGlitchTest.Rainbow without throttling
    - Added throttling to about 1,5 MB/s
    - Example video frame rate looked still ok with throttling

## [v4.0.0-preview] - 2022-11-18
A preview version (v4.0.0-preview) is currently available on nuget. At the moment there isn't a migration guide, but Jon Skeet has a project that show a the changes he had to make: https://github.com/OpenMacroBoard/StreamDeckSharp/issues/45#issuecomment-1079933751
Alternatively you can also take a look at the changes of the example projects: [Changes example projects](https://github.com/OpenMacroBoard/OpenMacroBoard.ExampleCollection/compare/1104c4f...3203bff)

## [3.2.0] - 2021-09-04
- Support for Stream Deck MK.2 (by jdahlblom - https://github.com/OpenMacroBoard/StreamDeckSharp/pull/36)
- Remove old cooldown mechanism and replace with a new throttle mechanism that limits the write speed
- Fix a few reported gaps between buttons (again)

## [3.0.0] - 2021-03-05
- Added HidSharp Source to SteamDeckSharp, because the original HidSharp does not have a strong name we sign it here and ship it with StreamDeckSharp. This is required so we can ship new versions of StreamDeckSharp that reference an already existing version of OpenStreamDeck.SDK

## [2.2.0] - 2020-08-24
- Improve accuracy of the reported gaps between buttons (is used to draw "fullscreen" for example)

## [2.1.0] - 2020-08-22
- Added `StreamDeck.CreateDeviceListener()` that allows to keep track of stream decks between reconnects and provides events to react to connection changes.

## [2.0.0] - 2020-06-05
- Drop .NET 4 support. In theory one could still port back the code to .NET 4 but it's not worth it to still maintain that. netstandard20 is the only target from now on.

## [1.1.0] - 2020-03-14
- A lot of code cleanup (+ static analyzers to enforce rules)
- Added locks around hidstream access to fix some glitches
- Switch to semantic(-ish) versioning
- Fix alignment issue with keys that weren't 72px but 96px

## [0.3.5] - 2019-11-28
### Changed
  - Prepare for netstandard2 release
  - Switch to HidSharp (because of netstandard support)
  - Change the stream deck Xl jpg encoder (the old one was from WPF, which is not supported on netstandard)
  - Switch to new csproj format and embedded nuspec
  - Remove old build stuff (switched to nuke.build)
  - New icon for the nuget package

### Added
  - Support for Stream Deck Rev2 :tada: (Thanks to patrick-dmxc for reporting that)

## [0.3.4] - 2019-06-22
### Added
  - Stream Deck XL now correctly
      - reports firmware version
      - reports serial number
      - shows the logo
      - sets the brightness

### Changed
  - It's now possible to open devices without caching (not recommended)
  - Lower key cooldown for Mini and XL variant, because they don't suffer
    from images glitches like the classic stream deck. This improves the
    framerate for cached handles (try the video example ^^)
  - `IHardware` now has a `DeviceName` property
  - Cleaned up a lot of things

## [0.3.2] - 2019-06-19
### Added
  - Support for Stream Deck XL :tada:

## [0.3.1] - 2019-01-26
### Added
  - Implement `GridKeyPositionCollection` to make dealing with keyboard layouts simpler
  - New `IStreamDeckBoard` for easier access to `GridKeyPositionCollection` Keys
    (Use pattern matching on `IMacroBoard` to get `GridKeyPositionCollection`)
  - Methods to get serialnumber and firmware version from `IStreamDeckBoard`

### Changed
  - Change nuget package to license expression

## [0.2.0] - 2018-08-25 - *OpenMacroBoard* :tada:
Elgato Systems released the *"Stream Deck Mini"* a few weeks ago so I decided to refactor
`StreamDeckSharp` and use a more generic approach that makes it possible to implement
many different macro boards (with LCD buttons) - even ones with buttons that are not placed in a grid layout (like keyboards).

Because of this changes I decided to split `StreamDeckSharp` into a generic part called `OpenMacroBoard.SDK`
and the StreamDeck specific part still called `StreamDeckSharp` and to change the organization name from `OpenStreamDeck` to `OpenMacroBoard` to reflect the generic nature.

### Added
  - `OpenMacroBoard.VirtualBoard` to allow developing software for macro boards (eg. Stream Deck) without real hardware.
  - A bunch of unit tests
  - `IKeyBitmapDataAccess` to retrieve raw RGB data from KeyBitmaps
  - `IKeyPositionCollection` to allow for complex key layouts.
  - `DrawFullScreenExtension` is now part of the library (instead of just an example project)
  - More unit tests
  - Support for different LCD key resolutions
### Changed
  - Interface name `IStreamDeck` to `IMacroBoard`
  - KeyId order for the stream deck changed to be more intuitive
    _(left-to-right and top-to-bottom)_

## [0.1.10] - 2018-04-30
### Added
  - StreamDeck.EnumerateDevices to discover all connected StreamDeck devices.

## [0.1.9] - 2018-02-09
### Added
  - KeyBitmaps now overrides `Equals`, `GetHashCode`, `==` and `!=` and implements `IEquatable<KeyBitmap>`
### Changed
  - Renamed many classes  
    _(remove "StreamDeck"-prefix, thats what namespaces are for)_
  - Moved examples to separate repository
### Fixed
  - Image glitches  
    _Use the same buffer for hid reports and added a cooldown of 75ms for each key,
	this should prevent reuse of memory before async (overlapped) write is finished_
	
## [0.1.8] - 2018-01-29
### Added
  - Example _"DrawFullScreen"_  
    _(Shows how to draw a single image that spans over all 15 keys)_  
    You should check out the video demo in the wiki ;-)
### Fixed
  - Button Images created with `FromRawBitmap` are now correctly flipped
  
  
## [0.1.7] - 2018-01-29
### Changed
  - HidLibrary optimizations (thanks to Sam Messina)
    - Don't copy write buffer.
    - Remove EventMonitor
    - Add DeviceChangeNotifier _(no more polling)_
  - Number of write threads changed to one.
  
## [0.1.6] - 2018-01-27
### Changed
  - Target Framework now .Net 4.0  
    _(XP should in theory be supported now ^^)_
  - Remove async/await methods in HidLibrary to support 4.0
  
## [0.1.4] - 2018-01-27
### Changed
  - `IStreamDeck` no longer supports raw bitmap as argument.  
    _(Use `StreamDeckKeyBitmap.FromRawBitmap`) instead_
  - Factory methods for GDI and WPF stuff moved to `StreamDeckKeyBitmap`
  - Update _"Drawing"_ example to reflect that.
  
## [0.1.3] - 2018-01-27
### Added
  - New extension method for `IStreamDeck` to apply raw bitmap to buttons
  - HidLibrary forked and included as a submodule
### Changed
  - Changed IStreamDeck to support dis- and reconnects.  
    _Backend doesn't support it now, but the interface is ready :-)_
  - Refactoring HID communication to make `StreamDeckHID` simpler.
### Fixed
  - Exception in Dispose  
    _ShowLogo tested if object was disposed after it was marked as such_
  - Timeout for HID write operations, because they keep blocking forever after disconnecting (and reconnecting) the device.
  
## [0.1.2] - 2018-01-25
### Added
  - `IStreamDeck.ShowLogo()` to show the default stream deck logo
  - Extention methods for `IStreamDeck` to create button images from `System.Drawing` and `System.Windows` (WPF) elements.  
    _This should make it easier to create button images programmatically (e.g. adding text to a button)_
  - Example _"Drawing"_

## [0.1.1] - 2017-06-29
  - First alpha release
  - HID communication based on [HidLibrary](https://github.com/mikeobrien/HidLibrary)
  - Examples _"Austria"_ and _"Rainbow"_
  
