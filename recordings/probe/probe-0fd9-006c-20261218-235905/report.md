# Device probe: Stream Deck XL (0fd9:006c)

Written by StreamDeckSharp.DeviceProbe, 2026-12-18 22:54:04Z, on Microsoft Windows 10.0.26300.

## What the device says about itself

| | |
|---|---|
| Vendor ID, product ID | `0x0FD9`, `0x006C` |
| Product name | Stream Deck XL |
| Manufacturer | Elgato |
| Device release | 0.0 |
| Serial number (USB) | CL15K1A00128 |
| Longest input report | 512 bytes |
| Longest output report | 1024 bytes |
| Longest feature report | 32 bytes |
| Known to the library as | Stream Deck XL |
| Unit information (report 0x08) | 8 columns, 4 rows, keys 96 x 96, screen 1024 x 600 |

## What was found out

| What | Result | Note |
|---|---|---|
| Keys | 8 columns, 4 rows |  |
| Key reports | main protocol: 01 00, the count (32) as two bytes, then one byte for each button |  |
| Key numbers in reports | row by row from the top left, beginning with 0 |  |
| Images | main protocol, JPEG (HidComDriverStreamDeckJpeg with Rotation = None), 96 x 96 pixels |  |
| Image orientation | before it goes to the driver, an image has to be turned 180 degrees (Rotate180) |  |
| Image size | 96 x 96 pixels | as the device says in report 0x08 |
| Key numbers for images | the same as in the reports |  |
| Colors | right |  |
| Brightness | works |  |
| Logo | works |  |
| Other input | the device has nothing but keys |  |
| Other screens | none |  |
| Whole screen image | works: 1024 x 600 pixels with command 0x08, turned 180 degrees (Rotate180) | the library does not use this command |
| Columns on the screen | the first begins at x = 14.3 (13.5 to 15), the last at x = 912 (911.5 to 912.5): gap 32.2 pixels, between 32.1 and 32.4 (from 26 answers: 0 against it, 10 times no difference) | the library has a gap of 38 |
| Rows on the screen | the first begins at y = 47.3 (46.5 to 48), the last at y = 452 (451 to 452.5): gap 38.9 pixels, between 38.3 and 39.3 (from 31 answers: 3 against it, 8 times no difference) | the library has a gap of 38 |
| Gaps | not measured |  |
| Library (Stream Deck XL) | draws the keys right |  |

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
| 0x08 | `0804086000600000045802020001040400000000000000000000000000000000` | `.`...X |
| 0x03 | `0300000000000000000000000000000000000000000000000000000000000000` |  |
| 0x07 | `070CAC741D08312E30302E303036000000000000000000000000000000000000` | t..1.00.006 |
| 0x05 | `050C8436E39A312E30312E303030000000000000000000000000000000000000` | 6..1.01.000 |
| 0x04 | `040CE20E54B3302E30312E303036000000000000000000000000000000000000` | T.0.01.006 |
| 0x06 | `060C434C31354B31413030313238000000000000000000000000000000000000` | CL15K1A00128 |
| 0x09 | `0902000200A55400000000000000000000000000000000000000000000000000` | T |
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
