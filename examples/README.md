# Examples

This is a collection of some examples using `OpenMacroBoard`. If no real hardware is connected a virtual deck will be spawned to show the examples.

Two examples are for boards with more than keys (dials, touch strips, info screens):

- `OpenMacroBoard.Examples.DialsAndTouch`: a small mixer. Dials set levels, pushing a dial mutes, the touch strip
  shows the levels and takes taps, long presses and swipes. Try it without hardware: start the virtual board
  with `--preset plus` or `--preset neo`.
- `OpenMacroBoard.Examples.RecordingGuide`: records how a device really talks, so the library can be checked
  against devices the maintainer does not own. It leads through numbered tasks (draw on everything, press every
  key, turn every dial, touch the strip) and writes a folder with a log of what happened when. Questions are
  answered by pressing keys on the device or on the PC keyboard.
  - Two kinds of runs: this library drives the device (`--mode library`), or the Elgato software does and the
    guide only says what to do (`--mode elgato`).
  - It records the USB traffic itself and keeps only the packets of the Stream Deck: on Windows with
    [USBPcap](https://desowin.org/usbpcap/) installed and administrator rights, on Linux with root rights
    (it reads the kernel's USB monitor `usbmon`, no other tool is needed, and offers to start itself again
    with `sudo`). Elsewhere, start your own capture when it asks for it.
  - The console shows only the current task and question (the question in white, the rest in gray). `S` skips
    a question, `R` starts the current task again, for example when you looked away while the logo was shown.
  - After a recording it offers another one (a new folder each), so several recordings need only one start
    and the rights only once.
  - The Elgato software does not exist for Linux, so on Linux there is only the run with this library.
  - `--tasks 3,5-7` runs only some tasks, `--virtual` tries the guide with any board (also the virtual board)
    without recording, `--filter-capture out.pcap in.pcap` reduces a capture made by hand (USBPcap, or
    `usbmon` with tcpdump or Wireshark) to Elgato devices, `--usbmon-device /dev/usbmon2` records one USB bus
    instead of all (Linux).
