# Recordings

How real devices talk: one folder for each run of `OpenMacroBoard.Examples.RecordingGuide` (see
[examples](../examples/README.md)). The library is checked against them.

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
the tool lists its options. Its classes `Recording` and `UsbCaptureFile` can be used from code, as the tests do.

## Tests

`RecordingTests` (in `tests/StreamDeckSharp.Tests`) runs for every folder here. It gives the library what the
device sent and compares the events with the log, and it checks that the library still sends the reports the
device was seen to accept. A new recording is tested as soon as its folder is here.

What the recordings proved, and what is still assumed, is listed in [doc/DeviceDetails.md](../doc/DeviceDetails.md).
