# Device Details

## Communication protocol(s)
Different Devices use a different communication protocol to send bitmaps and key press events. Here is a collection of links with some implementations and details about the raw HID communication.
- https://github.com/OpenMacroBoard/StreamDeckSharp/tree/master/src/StreamDeckSharp/Internals
- https://gist.github.com/cliffrowley/d18a9c4569537b195f2b1eb6c68469e0
- https://github.com/Julusian/node-elgato-stream-deck/tree/master/packages/core/src/models
- https://den.dev/blog/reverse-engineering-stream-deck/

## What was checked with real devices

The newer devices were implemented from Elgato's [Stream Deck HID API](https://docs.elgato.com/streamdeck/hid/)
documentation. This is the list of what was checked with a device since and what is still an assumption.
"Recorded" means: there is a run of the RecordingGuide example in the folder [recordings](../recordings/README.md)
in which this library drove the device, the USB traffic was captured and a person answered what the device
showed. The recordings are an archive: no test reads them. What was learned from one is a test with the bytes
in it (`RecordedDeviceTests`, and the tests for serial number and firmware version).

### Recorded

| Device | Product ID | Firmware | Recorded on |
| --- | --- | --- | --- |
| Stream Deck | `0x0060` | 1.0.191203 | Windows |
| Stream Deck Mini | `0x0063` | 2.03.001 | Windows |
| Stream Deck MK.2 | `0x0080` | 1.01.000 | Windows |
| Stream Deck + | `0x0084` | 2.0.3.1 | Windows, Linux |

For all four: the lengths of the reports, firmware version and serial number, brightness, the order of the
keys, the order of the colors, the orientation and the edges of key images, key presses (also two at once).
The logo was seen on all but the first Stream Deck, where the question was skipped. Reconnecting worked on
Windows; on Linux it did not, which led to a fix that was not recorded again yet.

For the Stream Deck + in addition:

- Key images are 120 x 120 and are not rotated.
- The image of the touch strip (800 x 100) is shown correctly when sent with "Update Partial Window Image" (`0x0C`).
- Dials: the reports for turning and pushing, also turning while pushed. A slow full turn gave 30 steps in
  both recordings. A fast spin puts several steps into one report (seen: up to 3). The task "spin fast
  clockwise" was done counterclockwise by mistake in both recordings, so its steps are negative; fast
  clockwise turns are not recorded.
- Touch strip: tap, long press and swipe with their positions. A finger that moves slowly sends nothing, and
  two fingers at once are one long press.

### Seen in the recordings, not explained

- **The first click of a dial can be lost.** In both recordings, dials 1 and 2 were turned one click clockwise
  and the device sent no report at all for it; the first report came when the dial was turned back. The capture
  is taken below the HID driver, so the click is lost in the device, not in this library or the operating
  system. The first report of dials 3 and 4 was the expected one. Whether the Elgato software sees the same is not known
  (there is no recording with it yet).
- Taps at the top and bottom edge of the touch strip were reported with y = 31 and y = 90, taps at the left and
  right end with x = 18 and x = 795. The exact range of the positions is not known.

### Checked without a recording

- **Stream Deck Neo** (`0x009A`, firmware 1.00.013): looked at with the DeviceProbe tool on 2026-12-19 on
  Windows (three reports in `recordings/probe/probe-0fd9-009a-…`). The library draws the keys right (4 x 2,
  images of 96 x 96 turned by 180 degrees, key numbers, colors), key presses, brightness and logo work, and
  the report sizes are the expected ones. The info screen takes an image of 248 x 58 with "Update Window
  Image" (`0x0B`), turned like the key images. The two touch sensors are the buttons 8 and 9, and their lights
  take a color with "Fill Button with Color". The gaps between the keys are 30 pixels. The probe sent the
  commands for the info screen and the lights itself; that the library sends the same bytes is checked by
  `StreamDeckHidSpecTests`, not with the device.
- **Stream Deck + XL** (`0x00C6`): a user reported that it works with `11.0.0-beta.3`
  ([#75](https://github.com/OpenMacroBoard/StreamDeckSharp/issues/75)): the device is found, the 36 keys, the
  dials and the touch strip work. There is no probe report and no recording of it.

### Still assumed

Where the code differs from Elgato's documentation, or does something the documentation does not mention, is
listed for each device in [DeviceAssumptions.md](DeviceAssumptions.md).

- **Stream Deck Module 6**: everything. No device was connected to this library.
- **Stream Deck + XL**: the details that the report of the user does not go into, for example the 30 steps
  for a full turn of a dial (taken from the Stream Deck +), the order of the dials, whether touch positions
  are in the visible orientation, and the positions on the board.
- **Stream Deck Neo**: where the info screen is on the whole screen, and how much of its image the case
  shows (on the device that was looked at, the right edge was hidden).
- **Product IDs** `0x00A5` (MK.2 with scissor keys), `0x00B9` (Module 15), `0x00B3` (Mini "Discord edition"):
  from the documentation, assumed to behave like the device they are registered as.
- **Positions and gaps** of the Stream Deck +, + XL and Neo (`Area` of touch strip, info screen and sensors, and
  the gaps between the keys) are from the diagrams of Elgato's documentation. Measured with the DeviceProbe tool
  and found as in the diagrams: the gaps of the + and of the Neo, and the place of the touch strip of the +.
  Not measured: everything of the + XL, and the info screen and sensors of the Neo. The positions of the dials
  are estimates. A capture can not show positions; the gap test of the DeviceProbe tool can measure the gaps.
- **Transfer speed**: the limit of 1.5 MB/s for the Stream Deck +, + XL and Neo is taken from the MK.2. Whether
  they need it was not tested.
- **Brightness report of the newer devices**: the bytes after the percent value (`23 B8 01 ...`, and
  `A5 49 CD 02 FE 7F` near the end) come from an old capture of the Elgato software and have no known meaning.
  The devices accept the report with them.
- What the **Elgato software** itself sends to any of these devices: there is no recording in the mode `elgato` yet.
- **Linux**: reading feature reports was fixed after the recording there, with HidSharp's code as the proof
  and not a new recording.

## Stream Deck Rev1
### Teardown

- https://www.youtube.com/watch?v=_ha2LdSAvXU (German, with Hardware Details)
- https://www.youtube.com/watch?v=9apO--Qpz58 (English, 30min uncut)
- https://www.youtube.com/watch?v=rOQu9_t2zOY (No commentary, just music)
- https://imgur.com/gallery/XyKiL

### Hardware
According to description of the German tear down video:

|                           |                                     |
| ------------------------- | ----------------------------------- |
| Display                   | LD043H10-40NC-K3 4,3" 480x272 Pixel |
| Processor                 | 400MHZ ATSAM9G45                    |
| SDRAM                     | 512MBit winbond W9751G6KB5I         |
| Flash                     | 1GBit winbond W29N01GVSIAA          |
| 3,3V LDO                  | TLV1117-33                          |
| Adjustable LDO            | TJ4203GSF5-ADJ (2x)                 |
| Stepper for LED Backlight | AME5142                             |

## Stream Deck Mini
No details atm.

## Stream Deck XL

### Button Auto-Press Issue
My (and according to a quick google search also some other customers) Stream Deck XL started to automatically
trigger random buttons and sometimes event kept some buttons pressed for quite a while.

It looks like the Stream Deck XL has a design issue where some buttons are randomly pressed.
For my device (and according to some other customer videos) the following buttons seem to be affected:

🔲🔲🔲❌🔲🔲🔲🔲
🔲🔲🔲❌🔲🔲❌❌
🔲🔲🔲❌🔲🔲🔲🔲
🔲🔲🔲❌🔲🔲🔲🔲

- More details about the issue:
    - Reddit
        - https://www.reddit.com/r/ElgatoGaming/comments/cb6lf2/streamdeck_xl_a_button_keeps_pressing_itself/
        - https://www.reddit.com/r/ElgatoGaming/comments/a3duq0/pressing_stream_deck_buttons_will_push_random/
        - https://www.reddit.com/r/ElgatoGaming/comments/a3ce30/bug_stream_deck_buttons_randomly_press_themselves/
    - Amazon
        - https://www.amazon.com/-/de/gp/customer-reviews/R3MUHRTR603RM2/ref=cm_cr_arp_d_viewpnt?ie=UTF8&ASIN=B07RL8H55Z#R3MUHRTR603RM2
    - YouTube
        - https://www.youtube.com/watch?v=e3pW7UE9Ngw
        - https://www.youtube.com/watch?v=oPw5ESehcUM

I wrote a quick diagnostics tool OpenMacroBoard.Examples.ButtonPressDiagnostics