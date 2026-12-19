# Device probe: Stream Deck MK.2 (0fd9:0080)

Written by StreamDeckSharp.DeviceProbe, 2026-12-18 23:15:11Z, on Microsoft Windows 10.0.26300.

## What the device says about itself

| | |
|---|---|
| Vendor ID, product ID | `0x0FD9`, `0x0080` |
| Product name | Stream Deck MK.2 |
| Manufacturer | Elgato |
| Device release | 0.0 |
| Serial number (USB) | DL30K1A79748 |
| Longest input report | 512 bytes |
| Longest output report | 1024 bytes |
| Longest feature report | 32 bytes |
| Known to the library as | Stream Deck MK.2 |
| Unit information (report 0x08) | 5 columns, 3 rows, keys 72 x 72, screen 480 x 272 |

## What was found out

| What | Result | Note |
|---|---|---|
| Keys | 5 columns, 3 rows |  |
| Key reports | main protocol: 01 00, the count (15) as two bytes, then one byte for each button |  |
| Key numbers in reports | row by row from the top left, beginning with 0 |  |
| Images | main protocol, JPEG (HidComDriverStreamDeckJpeg with Rotation = None), 72 x 72 pixels |  |
| Image orientation | before it goes to the driver, an image has to be turned 180 degrees (Rotate180) |  |
| Image size | 72 x 72 pixels | as the device says in report 0x08 |
| Key numbers for images | the same as in the reports |  |
| Colors | right |  |
| Brightness | works |  |
| Logo | works |  |
| Other input | the device has nothing but keys |  |
| Other screens | none |  |
| Whole screen image | works: 480 x 272 pixels with command 0x08, turned 180 degrees (Rotate180) | the library does not use this command |
| Columns on the screen | the first begins at x = 11 (10 to 11.5), the last at x = 399 (398.5 to 399.5): gap 25.0 pixels, between 24.8 and 25.4 (from 24 answers: 0 against it, 11 times no difference) | the library has a gap of 32 |
| Rows on the screen | the first begins at y = 5 (4.5 to 5.5), the last at y = 199 (198.5 to 199.5): gap 25.0 pixels, between 24.5 and 25.5 (from 24 answers: 0 against it, 15 times no difference) | the library has a gap of 32 |
| Gaps | not measured |  |
| Library (Stream Deck MK.2) | draws the keys right |  |

## Reports in the report descriptor

- Input report 0x01, 512 bytes
- Output report 0x02, 1024 bytes
- Feature report 0x03, 32 bytes
- Feature report 0x07, 32 bytes
- Feature report 0x05, 32 bytes
- Feature report 0x04, 32 bytes
- Feature report 0x06, 32 bytes
- Feature report 0x08, 32 bytes
- Feature report 0x09, 32 bytes
- Feature report 0x0A, 32 bytes
- Feature report 0x0B, 32 bytes
- Feature report 0x0C, 32 bytes

## Feature reports as read

| ID | Bytes | As text |
|---|---|---|
| 0x08 | `08030548004800E0011001040501040400000000000000000000000000000000` | H.H |
| 0x03 | `0300000000000000000000000000000000000000000000000000000000000000` |  |
| 0x07 | `070C9F8E29E3312E30302E303031000000000000000000000000000000000000` | ).1.00.001 |
| 0x05 | `050CF45FEDA6312E30312E303030000000000000000000000000000000000000` | _..1.01.000 |
| 0x04 | `040C3E45644C312E30302E303033000000000000000000000000000000000000` | >EdL1.00.003 |
| 0x06 | `060C444C33304B31413739373438000000000000000000000000000000000000` | DL30K1A79748 |
| 0x09 | `09010001001F2700000000000000000000000000000000000000000000000000` | ' |
| 0x0A | `0A04000000000000000000000000000000000000000000000000000000000000` |  |
| 0x0B | `0B02000000000000000000000000000000000000000000000000000000000000` |  |
| 0x0C | `0C08000000000000000000000000000000000000000000000000000000000000` |  |

## Input reports that are no key reports

```
(none)
```

## Report descriptor

```
050C0901A10185010A00FF150025FF3500450065005500750896FF01810285020A00FF96FF039102850325014501750195F8B1038507B1038505B1038504B1038506B1038508B1038509B103850AB103850BB103850CB103C100
```
