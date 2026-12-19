# Changelog OpenMacroBoard.SDK
All notable changes to this project will be documented in this file.
I'm trying to keep it up to date, but I'm a lazy bastard - when in doubt - check out the commit log ;-)

## [Unreleased]
The SDK no longer depends on ImageSharp. See [Migrating from the ImageSharp based API](../../doc/migrating-from-imagesharp.md).

### Added
  - Boards can have more than keys. `IMacroBoard` describes four kinds of parts and `Keys` stays what it was:
    - `Displays`: everything that shows an image (key displays, touch strips, info screens, single lights as displays of one pixel), set with `SetDisplayBitmap(displayId, bitmap)`.
    - `Buttons`: everything that can be pressed (keys, touch sensors, the push function of dials), reported by `ButtonStateChanged`. `ButtonInfo.Display` is the display of a button, or `null`.
    - `Dials`: endless rotary encoders, reported by `DialRotated` with `Steps` (clicks, positive is clockwise) and `Turns` (share of a full turn). `DialInfo.Button` is the button of a dial that can be pushed, or `null`.
    - `TouchSurfaces`: reported by `Touched` as finished gestures (`TouchGesture.Tap`, `LongPress`, `Flick`) with positions. `TouchSurfaceInfo.Display` is the display below the surface, or `null`.
    - Keys come first in `Displays` and `Buttons`: key `i` is display `i` and button `i`. A board has no empty placeholders; what it does not have is not in the lists.
    - All new members have default implementations for boards that only have keys, so existing implementations of `IMacroBoard` keep compiling and working: each key is a display and a button, key events are also raised as button events.
  - `BoardLayout` and `BoardLayoutBuilder` describe such a board (for device providers and tests).
  - `MacroBoardAdapter` passes the new members through (`SetDisplayBitmap` is virtual, new `OnButtonStateChanged`, `OnDialRotated`, `OnTouched`). An image set with `SetDisplayBitmap` for a key goes through `SetKeyBitmap`, so adapters that only override `SetKeyBitmap` (like the press effect) keep working. `WithDisconnectReplay` also restores displays that are no keys.
  - `InMemoryMacroBoard` can have all of it: constructor with a `BoardLayout`, `GetDisplayBitmap`, `DisplayBitmapChanged`, `SetButtonState`, `IsButtonDown`, `RotateDial`, `Touch`.
  - SocketIO: boards announce what they have besides keys, and applications that find a board with `SocketIOBoardListener` get its displays, buttons, dials and touch surfaces. Old and new versions work together for keys: an old application sees only the keys of a new board, and a new application sees only the keys of an old host. A `SocketIODeviceReference` created by hand describes keys only.
  - VirtualBoard: dials (`--dials`), a touch strip (`--touch-strip`) and presets that look like Stream Deck +, + XL and Neo (`--preset plus`, `plus-xl`, `neo`). On the page the mouse wheel turns a dial and a click pushes it; the touch strip takes taps, long presses and swipes.
  - `GridKeyLayout` can have different gaps between columns and between rows: a constructor with `gapSizeX` and `gapSizeY`, and the properties `GapSizeX` and `GapSizeY` (also on `IKeyLayout`, where they default to `GapSize`). `GapSize` stays and is the gap between columns. SocketIO passes the gap between rows on as `gy` when it differs; old versions ignore it and use one gap.
  - `ButtonPressEffectConfig.CornerRadius`: round corners for the smaller image that `WithButtonPressEffect` shows while a key is pressed, as a share of its shorter side (0.5 makes a square image a circle). The default is 0, which leaves the corners as they were.
  - `InMemoryMacroBoard`: a board that only exists in memory, to test an application without a device and without SocketIO. It remembers the key images and the brightness (`GetKeyBitmap`, `Brightness`, `IsLogoShown`), and a test presses keys with `SetKeyState` and unplugs the board with `IsConnected = false`. The events `KeyBitmapChanged` (with the new `KeyBitmapChangedEventArgs`) and `BrightnessChanged` tell about changes; the virtual board is built on this class now.
  - New package `OpenMacroBoard.SDK.KeyBitmap.SkiaSharp`: `KeyBitmap.Create.FromSkiaCanvas` (draw text and shapes on a SkiaSharp canvas) and `KeyBitmap.Create.FromSkiaBitmap`. It is the counterpart of the GDI package for Windows, Linux and macOS. The examples draw with it now and no longer use ImageSharp.
  - `IJpegEncoder`: interface for JPEG encoders, so device providers can let users bring their own encoder.
  - `OmbJpegEncoder`: built-in baseline JPEG encoder without unsafe code or native libraries.
  - `IImageDecoder`: interface for image decoders, and overloads of `KeyBitmap.Create.FromFile` and `FromStream` (and their async variants) that take a decoder, to load formats the built-in decoder does not support.
  - `OmbImageDecoder`: built-in decoder for BMP, PNG and JPEG files without unsafe code.
  - `ImageDecodingException`: the one exception the built-in decoder throws for unsupported, damaged or too large images.
  - `KeyBitmap` extension methods `Resize`, `Rotate90`, `Rotate180`, `Rotate270`, `FlipHorizontal` and `FlipVertical`.
  - `OmbResizeMode` (`BoxPad`, `Pad`, `Crop`, `Stretch`) and a `Resize` overload that takes it.

### Changed
  - **Breaking:** `KeyBitmap.Create.FromFile` and `FromStream` (and their async variants) decode images with the built-in decoder instead of ImageSharp. Supported are BMP (uncompressed), PNG (all color types and bit depths, interlaced or not) and JPEG (baseline and progressive, grayscale and color). Other formats that ImageSharp could read (GIF, WebP, TIFF, ...) and CMYK JPEG files are rejected with `ImageDecodingException`. JPEG files are turned the way their EXIF orientation says (photos from phones and cameras load upright, like in image viewers); ImageSharp did not do that. Animation, color profiles and gamma are ignored. Images with more than 50 million pixels are rejected. To load other formats, pass your own `IImageDecoder`.
  - **Breaking:** `DrawFullScreenBitmap` takes a `KeyBitmap` and an `OmbResizeMode` instead of an ImageSharp image and ImageSharp's `ResizeMode`. The image is scaled with the SDK's own code, so it looks slightly softer than before.
  - `DrawFullScreenBitmap` covers all displays of a board, not only the keys. On boards that only have keys nothing changes.
  - `ButtonPressEffectAdapter` scales the pressed key with the SDK's own code instead of ImageSharp. The result looks the same, but the pixels at edges can differ slightly.
  - **Breaking:** a `KeyBitmap` always contains pixels now. Before, a bitmap could be "empty" (no pixel data, shown as black), and code that read the pixels had to check for that first. `KeyBitmap.Black` is a real black bitmap of one pixel now. See "Removed" for the two members that went away with this.
  - **Breaking** (silent, the code still compiles): `KeyBitmap` no longer compares by content. `==`, `!=`, `Equals` and `GetHashCode` now tell whether two variables refer to the same object; before they compared the size and every pixel. `KeyBitmap` also no longer implements `IEquatable<KeyBitmap>`. Code that skips an update "if the image did not change" still works, but no longer skips for two separately created, identical images. To compare the content, compare the pixels: `((IKeyBitmapDataAccess)a).GetData().Span.SequenceEqual(((IKeyBitmapDataAccess)b).GetData().Span)` (and the width and height).
  - **Breaking** (only for device providers): `IKeyBitmapDataAccess.GetData()` returns `ReadOnlyMemory<byte>` instead of `ReadOnlySpan<byte>`, so the pixels can be stored and used in asynchronous code. To migrate, use `GetData().Span`.

  - VirtualBoard is a web application now and runs on Windows, Linux and macOS. It shows the board on a page in the browser (default `http://127.0.0.1:28621/`) instead of a window. Applications reach it through SocketIO as before, and the CLI parameters are the same, plus `--web-port` and `--open-browser`. There is no Windows executable to download any more; start it with `dotnet run --project src/OpenMacroBoard.VirtualBoard`.

### Fixed
  - `MacroBoardAdapter.GetSerialNumber` returned the firmware version instead of the serial number. This affected every board wrapped with `WithButtonPressEffect`, `WithDisconnectReplay` or an own adapter.
  - `KeyBitmap.Create.FromBgra32Array` and `FromRgba32Array` created bitmaps with a pixel buffer that was a third too large (four bytes per pixel instead of three).
  - SocketIO: on Linux and macOS, applications did not find boards that are hosted on a loopback address (the default, `127.0.0.1`), because these systems do not deliver the discovery broadcast to a socket bound to that address. The host now answers discovery requests there too, but only requests that come from the same machine. The board itself is still reachable only on the address it is bound to.
  - SocketIO: disposing a `SocketIOMacroBoardHost` or a `SocketIOBoardListener` could end the whole process with an unhandled `SocketException` ("Operation canceled") from the discovery socket. Socket errors there are handled now.

### Removed
  - **Breaking:** `KeyBitmap.Create.Empty(width, height)`. Use `KeyBitmap.Black`, it is scaled to the size of the key.
  - **Breaking** (only for device providers): `IKeyBitmapDataAccess.IsEmpty`. Bitmaps are never empty any more, so the check can be deleted.
  - **Breaking:** `KeyBitmap.Create.FromImageSharpImage`, `ToImage`, `ImageSharpExtensions` and `ConditionalDisposable<T>`. The migration page shows the few lines that replace them.

## [0.4.0] - 2019-06-28
### Changed
  - Prepare for netstandard/netcore release
  - Removed `FromWpfElement` (because it's not available in netstandard2)
  - Switched to new csproj format (Microsoft.Net.Sdk)
  - Removed nuspec (covered by new project format)

## [0.3.0] - 2019-01-23
### Added
  - Add `GridKeyPositionCollection` (to simplify KeyCollections for rectangular layouts)
### Fixed
  - Update nuget [depricated licenceUrl](https://docs.microsoft.com/en-us/nuget/consume-packages/finding-and-choosing-packages#license-url-deprecation) tag

## [0.2.1] - 2018-08-25
### Fixed
  - `KeyBitmap.Create.FromWpfElement` corrupted the image (and sometimes crashed) during convertion from `Pbgra32` to `Bgr24`

## [0.2.0] - 2018-08-25 - *OpenMacroBoard* :tada:
Check the Readme.md from the `StreamDeckSharp` Repo.
