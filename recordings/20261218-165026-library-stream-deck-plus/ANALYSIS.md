# Notes for analysing this recording

This folder was written by `OpenMacroBoard.Examples.RecordingGuide`.

- `run.jsonl`: one JSON object per line. `utc` is the PC clock, the same clock the
  capture uses for its packet times. `task` is the fixed number of the task (0 = outside
  of tasks). `kind` says what the line is: `sent` (the library was asked to send this,
  and the call had returned), `event` (what the library reported), `instruction`,
  `answer`, `picked-key`, `result` (what a task concluded), `task-start`, `task-end`.
- `task-retry`: the user asked to start the task again (for example because they did
  not look at the device in time). The `task-start` after it starts the task from its
  beginning, so what the task sent before is in the capture once more. Believe the
  last attempt: answers and results of the attempts before it are incomplete.
- `capture.pcap`: the USB traffic, reduced to devices with Elgato's vendor ID 0x0FD9.
  The link type in the file header says which kind it is: 249 = USBPcap (recorded on
  Windows), 189 = Linux usbmon with headers of 48 bytes (recorded on Linux; a request
  "S" and its answer "C" are two packets there). `capture-started` in the log names
  the tool. If the user recorded by hand the file has another name and may contain
  other devices.
- `capture-stopped` (Linux only) has `lostPackets`: more than 0 means the kernel
  dropped packets and the capture has gaps; -1 means the number could not be read.
- `images/`: the image files that were used as icons in a run with the Elgato software.

Read this before drawing conclusions:

- Answers come from a person. A single answer that contradicts the bytes may be a slip
  of the finger. Questions about colors, key order and orientation were asked more than
  once with the candidates shuffled; compare the repetitions before believing either.
- In a run with the library the answers were given by pressing keys on the device when
  `answer-check-result` says `onDevice: true`. The images of those answer keys and the
  key presses are in the capture too; `answer-keys-shown`, `answer-keys-cleared` and
  `answer` mark them, so they can be told apart from what a task tested.
- "Key N" in the log is the key number of the library. Whether that is the key the
  user saw is exactly what tasks 3, 4 and 10 check.
- A `connected False` event in the middle of a task means the cable or plug lost
  contact. Treat that task as unreliable.
- In a run with the Elgato software this program did not talk to the device. Times of
  `instruction` and `instruction-done` frame what the user did in the software.
- The capture started before the device was plugged in, so it contains the device's
  descriptors (vendor, product, serial number, HID report descriptor).
- The serial number of the device is in the capture and in the log on purpose.