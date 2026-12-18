# Recordings

How real devices talk: one folder for each run of `OpenMacroBoard.Examples.RecordingGuide` (see
[examples](../examples/README.md)). The library is checked against them.

Each folder has the USB traffic (`capture.pcap`, reduced to the Stream Deck), a log of what happened when
(`run.jsonl`) and `ANALYSIS.md`, which says how to read both.

The name of a folder is the local time of the run, who drove the device (`library` or `elgato`) and the device.

The serial number of the device is in the capture and in the log on purpose. Before adding a recording, check
that the folder has no `raw-*.pcap` files: those contain every USB device of the computer, also keyboards.
