# Assumptions about the newer devices

The Stream Deck +, + XL, Neo and Module 6, and the product ID of the Mini "Discord edition", were added in
December 2026 from Elgato's [Stream Deck HID API](https://docs.elgato.com/streamdeck/hid/) documentation
(read on 2026-12-18, text and diagrams). This page lists only where the code does something that the
documentation

- **says differently** (marked *differs*), or
- **does not say at all** (marked *not documented*).

What the code does exactly as documented is not listed, also when no device was ever tried. Examples: the
rotation of images for the + XL, the "Update Window Image" command of the Neo, the numbers of the keys (the
diagrams show them counted from the top left, row by row, as the code does), and the product IDs `0x00A5`
(MK.2 with scissor keys) and `0x00B9` (Module 15), which the documentation lists with the same commands as
the MK.2.

"Checked" means that a real device was recorded doing it (see [DeviceDetails.md](DeviceDetails.md) and the
folder [recordings](../recordings/README.md)). Of the devices on this page only the Stream Deck + was
recorded. A Stream Deck Neo was looked at with the probe tool on 2026-12-19 (three reports in
`recordings/probe/probe-0fd9-009a-…`), which settled most of what is assumed about it. For the
Stream Deck + XL there is the report of a user that it works with `11.0.0-beta.3`
([#75](https://github.com/OpenMacroBoard/StreamDeckSharp/issues/75)): it is found, the 36 keys, the dials and
the touch strip work. That says the device works as a whole; it does not settle the single rows of this page,
for which there is no probe report and no recording. The Module 6, the Mini 2022 and the Mini "Discord
edition" were never connected to this library.

| Device | Product ID | Checked with a device |
| --- | --- | --- |
| Stream Deck + | `0x0084` | yes |
| Stream Deck + XL | `0x00C6` | works for a user (#75): keys, dials, touch strip. No probe report and no recording, so no single row of this page was checked. |
| Stream Deck Neo | `0x009A` | mostly (probe reports, no recording): keys, brightness, logo, report sizes, gaps, size, command and rotation of the info screen, the sensors and their lights. Not yet: where the info screen is, and the transfer speed. |
| Stream Deck Module 6 | `0x00B8` | no |
| Stream Deck Mini "Discord edition" | `0x00B3` | no |

Where it helps, a row names what another open source library does
([python-elgato-streamdeck](https://github.com/abcminiuser/python-elgato-streamdeck), read on 2026-12-18).
That is a hint that something works with real devices, not a proof.

What is still to be found out, and how, is at the end: [Open questions](#open-questions).

## Stream Deck +, + XL and Neo together

These three use the same driver (`HidComDriverStreamDeckJpeg`), which the MK.2 and XL used before.

| | What the code does | What the documentation says | Checked |
| --- | --- | --- | --- |
| *differs* | **Brightness**: the report is `03 08 <percent> 23 B8 01`, zeros, and `A5 49 CD 02 FE 7F` at offset 24. The extra bytes come from an old capture of the Elgato software; their meaning is not known. | Only the percent value at offset 2; the rest of the report is zeros. | +, MK.2 and Neo accept it. + XL: no. |
| *not documented* | **Transfer speed**: images are sent with at most 1.5 MB per second. The number is the one the MK.2 needs to show images without glitches. | Nothing about how fast images may be sent. | Whether any of the three needs the limit, or a lower one, was never tested. |
| *differs* | **Report sizes**: input reports are expected with exactly 512 bytes, output reports with 1024 and feature reports with 32. Other sizes fail an assertion in debug builds only. | These are the *maximum* sizes. | +, MK.2 and Neo: yes. + XL: no. |
| *differs* | **Positions on the board** (the gaps between keys, and the `Area` of the info screen, touch strip and sensors) are taken from the diagrams of the documentation, with the first key at 0, 0. Three things can not be said with the layout of the library; see the table below. | A diagram of each device with the pixel positions on its screen. | The gaps of the + and the Neo and the place of the touch strip of the +: measured with the probe tool, as in the diagrams. The rest: no. A USB capture can not show them; the gap test of the probe tool can measure the gaps (see [Open questions](#open-questions)). |
| *not documented* | **Positions of the dials** are estimates: below the middle of each column of keys (+), and spread evenly below the touch strip (+ XL). | The diagrams end at the screen; the dials are not in them. | No. |

Where the positions in the code are not the ones of the diagrams (x, y, width x height in pixels of the screen,
counted from the first key, which the diagrams have at 13, 12 on the +, at 11, 32 on the + XL and at 3, 9 on
the Neo):

| Device | | Code | Diagram | Why |
| --- | --- | --- | --- | --- |
| + | Touch strip | 0, 368, 800 x 100 | -13, 368, 800 x 100 | The strip begins left of the first key, and a layout has no negative positions. |
| + XL | Gap between columns | 31 | 31 and 32 in turns | A grid has one gap between all columns. The last column is 4 pixels further left than in the diagram. |
| + XL | Gap between rows | 31 | 32, 30, 32 | A grid has one gap between all rows. No key is more than 1 pixel off. |

Everything else is as in the diagrams: the gaps of the + (99 between columns, 40 between rows) and of the Neo
(30), the info screen of the Neo (113, 253, 248 x 58), its sensors (0, 274 and 378, 274, each 96 x 16) and the
touch strip of the + XL (29, 642, 1200 x 100).

Measured on a Neo with the probe tool: the gaps are 30 pixels in both directions, as in the diagram. The first
key is at 4, 10 on the screen (the diagram has 3, 9), which changes nothing in the code, because it counts from
the first key. Where the info screen is on the screen was not measured yet.

## Stream Deck +

Everything in this section was seen with a device.

| | What the code does, or what the device did | What the documentation says |
| --- | --- | --- |
| *not documented* | A dial has **30 steps for a full turn** (`StepsPerTurn`). Measured twice with a slow full turn. | "Ticks", without a number for a full turn. |
| *differs* | The device sends **tap and long press reports with payload length `0x0E`**, like a swipe. The code does not look at the length. | `0x0A` for tap and press, `0x0E` for a flick. |
| *differs* | The byte at offset 5 of a touch report is **1 for a tap and a long press**, 0 for a swipe. The code ignores it. | "Number of fingers: N/A" and "Reserved: N/A". |
| *not documented* | **Touch positions** are taken as pixels of the 800 x 100 image of the touch strip, counted from its top left. The values seen fit that (x from 18 to 795, y from 20 to 90). The exact range is not known. | "Touch X-coordinate" and "Touch Y-coordinate", without origin, unit or range. |
| *not documented* | **The first click of a dial can be lost**: the device sent no report for it (seen in both recordings, for two of four dials). The library can not do anything about it. | Nothing. |
| *not documented* | A finger that moves slowly over the touch strip sends nothing, and two fingers at once are one long press. | Nothing. |

## Stream Deck + XL

A user reported that the dials and the touch strip of a + XL work with `11.0.0-beta.3`
([#75](https://github.com/OpenMacroBoard/StreamDeckSharp/issues/75)). The report does not go into the rows
below, so none of them was checked one by one; a wrong number of steps or touch positions that are turned
would not have to show in normal use.

| | What the code does | What the documentation says |
| --- | --- | --- |
| *not documented* | A dial has **30 steps for a full turn**, as measured with the Stream Deck +. | "Ticks", without a number for a full turn. |
| *not documented* | **Touch positions** are used as the device sends them, as pixels of the 1200 x 100 image counted from the top left. The device wants its images turned by 90 degrees; the code assumes that this does not apply to touch positions. | Nothing about the coordinates of touches. (For images of a part of the window it says "logical coordinates, without accounting for image rotation".) |
| *not documented* | **The dials are numbered from left to right**, in the order of their bytes in the report. | Nothing about which byte is which dial. |
| *differs* | The length of touch reports is not looked at. | `0x10` for a tap, `0x0A` for a press, `0x0E` for a flick. (The `0x10` may be a mistake of the documentation.) |

## Stream Deck Neo

Seen with a device (probe report of 2026-12-19): the lights of both sensors take a color with "Fill Button with
Color" and the indexes 8 and 9, as the code does it.

| | What the code does | What the documentation says |
| --- | --- | --- |
| *differs* | **The two touch sensors have a light of one color.** It is set with "Fill Button with Color" (feature report `03 06 <index> <red> <green> <blue>`) and the index 8 or 9. In the library each sensor is a display of 1 x 1 pixel. python-elgato-streamdeck sets the color of the sensors the same way. | A "Sensor Image" of 96 x 16 pixels, and the diagram shows an area of that size below each sensor. There is no command to send such an image. It does not say that "Fill Button with Color" works for a sensor. |

That the sensors are the buttons 8 (left) and 9 (right) is in the diagram of the documentation, and the device
reported them so.

## Stream Deck Mini family

Nothing in this section was seen with a Mini 2022, a Module 6 or a "Discord edition". The Mini that was
recorded (`0x0063`, firmware 2.03.001) is a device of the first revision.

The documentation has one page for the whole Mini family (Module 6 `0x00B8`, Mini `0x0063`, Mini 2022
`0x0090`, Mini Discord `0x00B3`) and says that all four use the same commands. The recorded Mini does not
behave as that page says. The page probably describes the newer devices only: python-elgato-streamdeck also
treats `0x0063` as the one device with feature reports of 17 bytes and reads 32 bytes from the other three.

So the code has three kinds of Mini. Applications see two: `Hardware.StreamDeckMini` finds the first three
product IDs, `Hardware.StreamDeckModule6` the fourth.

| | What the code does | What the documentation says |
| --- | --- | --- |
| *differs* | **The first Mini** (`0x0063`) sends input reports of 17 bytes, has feature reports of 17 bytes and gives its firmware version with the feature report `0x04`. Checked with the device. | For the whole family: input reports of 65 bytes, feature reports of 32 bytes, firmware version with the feature reports `0xA0` to `0xA2`. |
| *differs* | **The Mini 2022 and Mini Discord** (`0x0090`, `0x00B3`; in the code "Stream Deck Mini 2022") have feature reports of 32 bytes, as documented, and give their firmware version with `0x04`, as python-elgato-streamdeck reads it. The length of their input reports is not assumed. Wrong lengths only fail an assertion in debug builds: the sizes that are used come from the device itself. | As above. |
| *not documented* | **The Module 6** is taken to be the device that page describes: 65 bytes, 32 bytes, firmware version with `0xA1`. If the report descriptor of the device has no feature report `0xA1` but has `0x04`, the code reads `0x04` (python-elgato-streamdeck reads `0x04` for all four devices). Where the operating system does not give the descriptor, `0xA1` is read. | Does not say that devices of the family differ. |
| *differs* | **Images** are turned and mirrored (`Rotate270` and `FlipVertical`) for all of them. The first Mini shows them upright that way, and python-elgato-streamdeck does the same for all four. | "Rotate the image 90° clockwise". No mirroring. |
| *differs* | **Sending an image**: the byte at offset 4 is 1 only in the last report of an image, and the byte at offset 5 is the number of the key counted from 1. The first Mini accepts that, and python-elgato-streamdeck does the same for all four. | Offset 4 is a "Show Image flag" and offset 5 the "Key Index"; the diagram counts the keys from 0. No flag for the last report. |

## Not on this page

- The first Stream Deck (`0x0060`): Elgato's documentation does not cover it at all ("uses its own protocol").
  The code for it is older than this list and was checked with a device.
- Code that is older than December 2026 and was not changed since, for example the transfer speed limits of the
  Stream Deck and the MK.2.

## Open questions

What nobody has seen yet, and what to do with a device to settle it. For most of them it is enough to run the
probe tool ([tools/StreamDeckSharp.DeviceProbe](../tools/StreamDeckSharp.DeviceProbe/README.md)) and to
attach its report to an issue; the tool needs no special rights and takes about five minutes. "Report" below
means the `report.md` it writes. When a question is settled, remove it here, correct the section of the device
above, and put the fact into a test.

### Any device on this page without a probe report (+ XL, Module 6, Mini 2022, Mini Discord)

| Question | How to find out | What the result means |
| --- | --- | --- |
| Does the library draw the keys right? | Probe: the last question ("Now the library draws"), row "Library" of the report. | "draws the keys right": protocol, image size, rotation and key numbers are right. Otherwise the rows "Images", "Image orientation", "Image size" and "Key numbers" say what the device needs. |
| Are the report sizes the assumed ones? | Report: "Longest input / output / feature report". | Other sizes than in the section of the device: correct `Expected...ReportLength` of its driver. |
| Do brightness and logo work? | Probe: rows "Brightness" and "Logo". | "NO change to see" for brightness on a + XL or Neo: the extra bytes of the brightness report are the first suspect. |
| Which feature reports are there, and what is in them? | Report: "Feature reports as read". | Shows where the firmware version and the serial number are (compare with `FirmwareVersionFeatureId`, `SerialNumberFeatureId` and the `...ReportSkip` values of the driver). |
| Are the gaps between the keys right? | Probe: the optional gap test, rows "Gap between columns" and "Gap between rows". | "DIFFERENT" with the numbers of the library: correct the `GridKeyLayout` in `Hardware.cs`. |

### Stream Deck + XL

A user reported that the device is found and that keys, dials and touch strip work (#75), so the first
question of the table above ("Does the library draw the keys right?") is answered for it. The questions
below are still open, because the report does not say anything about them.

| Question | How to find out | What the result means |
| --- | --- | --- |
| Does the touch strip take an image of 1200 x 100 with command `0x0C`? | Probe: row "Other screens". | "fills the screen": as assumed. "fills a part" or "shows nothing": the size or the command is wrong. The probe does not turn this image, so it lies on its side if the device wants strip images turned like key images. |
| Do touch positions count from the top left of the strip as the person sees it? | Probe: "Other input". Tap the strip at its left end, then at its right end. In the report, bytes 6 to 9 of the reports that begin with `0102` are x and y. | x small at the left and near 1200 at the right: as assumed. Anything else: the positions are turned like the images, and `ReadInputReport` has to turn them back. |
| Are the dials numbered from left to right? | Probe: "Other input". Turn the dials one after the other from left to right. In the reports that begin with `0103`, the byte that is not zero moves. | It moves from offset 5 upwards: as assumed. |
| How many steps is a full turn of a dial? | Probe: "Other input". Turn one dial slowly once around and count the reports that begin with `0103`. | 30: as assumed. Another number: `DialStepsPerTurn`. |
| Do the keys need the speed limit of 1.5 MB per second? | Not with the probe. Run the ImageGlitchTest example and look for torn or missing images. | None: the limit can stay or go. Glitches: lower `BytesPerSecondLimit`. |

### Stream Deck Neo

Settled with the probe reports of 2026-12-19: the library draws the keys right, brightness and logo work, the
report sizes are the assumed ones, the gaps are 30 pixels, the info screen takes an image of 248 x 58 with
command `0x0B` and wants it turned 180 degrees like the images of the keys, the two sensors are the buttons 8
and 9, and their lights take a color with "Fill Button with Color".

| Question | How to find out | What the result means |
| --- | --- | --- |
| Where is the info screen on the 480 x 320 screen, and how much of its image is seen? | Probe: row "Other screen on the whole screen". On the device that was looked at, the frame at the right edge of the 248 x 58 image was not seen: the opening of the case may not be exactly over the pixels, and that may differ from device to device. | x = 116 to 363 and y = 262 to 319 would be the diagram (113, 253 counted from a first key at 3, 9). Other numbers: correct `WindowArea` in `Hardware.cs`, counted from the first key at 4, 10. Fewer pixels than 248 x 58: an application should keep away from the edges of the info screen. |

### Mini family

| Question | How to find out | What the result means |
| --- | --- | --- |
| Mini 2022 and Mini Discord: how long are the input reports? | Report: "Longest input report". | 17 or 65: set `ExpectedInputReportLength` of the variant "Stream Deck Mini 2022" (now 0, which means not checked). |
| Mini 2022, Mini Discord and Module 6: which feature report has the firmware version? | Report: "Feature reports as read", the rows `0x04` and `0xA0` to `0xA2`. | The row whose text looks like a version (for example `3.00.001`) is the one. For the Module 6 the library already takes `0x04` if `0xA1` is not there. |
| Module 6: are the images upright? | Probe: rows "Image orientation" and "Library". | "not turned" in "Image orientation" means the device wants what `HidComDriverStreamDeckMini` already does. |

### Stream Deck +

| Question | How to find out | What the result means |
| --- | --- | --- |
| Where are the dials below the touch strip? | Not with the probe. They are no screen; measure with a ruler against the keys. | `CreateDialRow` in `Hardware.cs`. |
