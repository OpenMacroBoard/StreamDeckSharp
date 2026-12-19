# Device probe: Stream Deck Neo (0fd9:009a)

Written by StreamDeckSharp.DeviceProbe, 2026-12-19 09:22:16Z, on Microsoft Windows 10.0.22631.

## What the device says about itself

| | |
|---|---|
| Vendor ID, product ID | `0x0FD9`, `0x009A` |
| Product name | Stream Deck Neo |
| Manufacturer | Elgato |
| Device release | 2.20 |
| Serial number (USB) | A7BSA43214LPI5 |
| Longest input report | 512 bytes |
| Longest output report | 1024 bytes |
| Longest feature report | 32 bytes |
| Known to the library as | Stream Deck Neo |
| Unit information (report 0x08) | 4 columns, 3 rows, keys 96 x 96, screen 480 x 320, other screen 248 x 58 |

## What was found out

| What | Result | Note |
|---|---|---|
| Keys | 4 columns, 2 rows |  |
| Key reports | main protocol: 01 00, the count (12) as two bytes, then one byte for each button | 4 more buttons than keys |
| Key numbers in reports | row by row from the top left, beginning with 0 |  |
| Images | main protocol, JPEG (HidComDriverStreamDeckJpeg with Rotation = None), 96 x 96 pixels |  |
| Image orientation | before it goes to the driver, an image has to be turned 180 degrees (Rotate180) |  |
| Image size | 96 x 96 pixels | as the device says in report 0x08 |
| Key numbers for images | the same as in the reports |  |
| Colors | right |  |
| Brightness | works |  |
| Logo | works |  |
| Other buttons | 2, with the numbers 8, 9 in the key reports (in the order they were used, which should be from left to right) | the key reports have room for 4 more buttons than keys |
| Lights of the other buttons | work with "Fill Button with Color" (feature report 03 06, then the number of the button, red, green, blue) | the probe made them dark again |
| Other input | 0 reports, see the end of this file |  |
| Other screens | 248 x 58 pixels with command 0x0B (as the Stream Deck Neo): fills a part of the screen |  |
| Other screens | 800 x 100 pixels with command 0x0C (as the Stream Deck +): fills a part of the screen |  |
| Other screens | 1200 x 100 pixels with command 0x0C (as the Stream Deck + XL): fills a part of the screen |  |
| Whole screen image | works: 480 x 320 pixels with command 0x08, turned 180 degrees (Rotate180) | the library does not use this command |
| Keys on the screen | not measured |  |
| Gaps | not measured |  |
| Library (Stream Deck Neo) | draws the keys right |  |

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
| 0x08 | `08030460006000E0014001040501040438F8003A000000000000000000000000` | `.`...@......8..: |
| 0x03 | `0300000000000000000000000000000000000000000000000000000000000000` |  |
| 0x07 | `070CD52793E1312E30302E303133000000000000000000000000000000000000` | '..1.00.013 |
| 0x05 | `050CD52793E1312E30302E303133000000000000000000000000000000000000` | '..1.00.013 |
| 0x04 | `040C1AA8C801312E30302E303033000000000000000000000000000000000000` | 1.00.003 |
| 0x06 | `060E413742534134333231344C50493500000000000000000000000000000000` | A7BSA43214LPI5 |
| 0x09 | `0900000000D12500000000000000000000000000000000000000000000000000` | % |
| 0x0A | `0A04000000000000000000000000000000000000000000000000000000000000` |  |
| 0x0B | `0B02200200000000000000000000000000000000000000000000000000000000` |   |
| 0x0C | `0C08000000000000000000000000000000000000000000000000000000000000` |  |

## Input reports that are no key reports

```
(none)
```

## Report descriptor

```
050C0901A10185010A00FF150025FF3500450065005500750896FF01810285020A00FF96FF039102850325014501750195F8B1038507B1038505B1038504B1038506B1038508B1038509B103850AB103850BB103850CB103C100
```
