# Recordings

How real devices talk: one folder for each run of `OpenMacroBoard.Examples.RecordingGuide` (see
[examples](../examples/README.md)). This folder is an archive to look things up in: nothing reads it when
the tests run, so the RecordingGuide example and the format of its log can change at any time. A recording
stays as it was made, also when a newer one looks different.

Each folder has the USB traffic (`capture.pcap`, reduced to the Stream Deck), a log of what happened when
(`run.jsonl`) and `ANALYSIS.md`, which says how to read both.

The name of a folder is the local time of the run, who drove the device (`library` or `elgato`) and the device.

The serial number of the device is in the capture and in the log on purpose. Before adding a recording, check
that the folder has no `raw-*.pcap` files: those contain every USB device of the computer, also keyboards.

## Looking into a recording

`tools/StreamDeckSharp.CaptureTool` reads the captures (USBPcap and usbmon) together with the log, so no other
tool and no script is needed:

```
dotnet run --project tools/StreamDeckSharp.CaptureTool -- summary recordings/<folder>
dotnet run --project tools/StreamDeckSharp.CaptureTool -- dump recordings/<folder> --task 13 --show log,in --collapse
```

`summary` shows the device, the feature reports, the kinds of input and output reports and the answers of the
person. `dump` shows the lines of the log and the USB transfers in the order they happened; without arguments
the tool lists its options.

## From a recording to a test

A new recording is tested by nothing. Somebody (a person or an agent) looks into it, and what it shows is
written down as a test that has the bytes in it and names the recording and the seconds they came from:

- What the device sent (keys, dials, touches) and what was read from it: a few bytes typed into a test, as in
  `RecordedDeviceTests`, `StreamDeckIoSerialNumberTests` and `StreamDeckIoFirmwareTests`
  (in `tests/StreamDeckSharp.Tests`).
- Images the device was seen to show correctly: the reports of one image, cut out into a file in
  `tests/StreamDeckSharp.Tests/RecordedReports` and listed in `RecordedDeviceTests`:

```
dotnet run --project tools/StreamDeckSharp.CaptureTool -- dump recordings/<folder> --from 66.843 --to 66.846 --show out --write <file>.bin
```

What the recordings proved, and what is still assumed, is listed in [doc/DeviceDetails.md](../doc/DeviceDetails.md).

## Reports of the DeviceProbe tool

`probe/` has one report for each device that was looked at with `tools/StreamDeckSharp.DeviceProbe`
(see its [README](../tools/StreamDeckSharp.DeviceProbe/README.md)): `report.md` to read and `report.json` with
the same content. A report says what a person saw on the device and what the device said about itself; no USB
traffic is in it. The name of a folder is `probe-<vendor ID>-<product ID>-<local time>`.

Like the recordings, the reports are an archive: nothing reads them when the tests run, and a report stays as
the version of the tool wrote it, so the rows of two reports can differ. The serial numbers are in them on
purpose.

The gaps between the keys in `src/StreamDeckSharp/Hardware.cs` come from these reports:

| Report | Device | What it shows |
|---|---|---|
| `probe-0fd9-0060-…` | Stream Deck (original) | Gaps of 25 and 26 pixels, measured by eye (good to about 2 pixels). The library had 30. |
| `probe-0fd9-0063-…` | Stream Deck Mini | Gaps of 27 and 29 pixels, measured by eye. Elgato's diagram has 28; the library had 32. |
| `probe-0fd9-006c-…` | Stream Deck XL | Columns begin at x = 14 and 912, rows at y = 47 and 452 on the 1024 x 600 screen: gaps of 32 and 39. The library had 38. |
| `probe-0fd9-0080-…` | Stream Deck MK.2 | Columns begin at x = 11 and 399, rows at y = 5 and 199 on the 480 x 272 screen: gaps of 25. The library had 32. |
| `probe-0fd9-0084-…` | Stream Deck + | First key at 13, 12 on the 800 x 480 screen, gaps of 99 and 40, touch strip at 0, 380: all as in Elgato's diagram and as the library has them. |
| `probe-0fd9-009a-…-095710` | Stream Deck Neo | Columns begin at x = 4 and 382, rows at y = 10 and 136 on the 480 x 320 screen: gaps of 30, as the library has them (Elgato's diagram has the first key at 3, 9). The library draws the keys right, and the info screen takes 248 x 58 pixels with command `0x0B`. |
| `probe-0fd9-009a-…-101730` | Stream Deck Neo | The touch buttons are the buttons 8 and 9, their lights work with "Fill Button with Color", and the image of the info screen has to be turned 180 degrees like the images of the keys: all as the library has it. Stopped with ESC at the image for the whole screen, which marked a corner that is not under a key on this device. |
| `probe-0fd9-009a-…-102410` | Stream Deck Neo | Buttons and lights as before, and the image for the whole screen works with the arrows that replaced the corner. This time the info screen was answered with "fills a part" for all three tries (the second and third show nothing on a Neo, so the screen still had the first image), and the tool of that moment then asked nothing more about it. Where the info screen is on the whole screen is still not measured. |
