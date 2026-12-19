# Device probe: Stream Deck Plus (0fd9:0084)

Written by StreamDeckSharp.DeviceProbe, 2026-12-19 00:34:34Z, on Microsoft Windows 10.0.26300.

## What the device says about itself

| | |
|---|---|
| Vendor ID, product ID | `0x0FD9`, `0x0084` |
| Product name | Stream Deck Plus |
| Manufacturer | Elgato |
| Device release | 1.10 |
| Serial number (USB) | EL18L1A06104 |
| Longest input report | 512 bytes |
| Longest output report | 1024 bytes |
| Longest feature report | 32 bytes |
| Known to the library as | Stream Deck + |
| Unit information (report 0x08) | 4 columns, 2 rows, keys 120 x 120, screen 800 x 480 |

## What was found out

| What | Result | Note |
|---|---|---|
| Keys | 4 columns, 2 rows |  |
| Key reports | main protocol: 01 00, the count (8) as two bytes, then one byte for each button |  |
| Key numbers in reports | row by row from the top left, beginning with 0 |  |
| Images | main protocol, JPEG (HidComDriverStreamDeckJpeg with Rotation = None), 120 x 120 pixels |  |
| Image orientation | before it goes to the driver, an image has to be not turned |  |
| Image size | 120 x 120 pixels | as the device says in report 0x08 |
| Key numbers for images | the same as in the reports |  |
| Colors | right |  |
| Brightness | works |  |
| Logo | works |  |
| Other input | 79 reports, see the end of this file |  |
| Other screens | 800 x 100 pixels with command 0x0C (as the Stream Deck +): fills the screen |  |
| Whole screen image | works: 800 x 480 pixels with command 0x08, not turned | the library does not use this command |
| Columns on the screen | the first begins at x = 13 (12.5 to 13.5), the last at x = 670 (669.5 to 670.5): gap 99.0 pixels, between 98.7 and 99.3 (from 24 answers: 1 against it, 12 times no difference) | the library has a gap of 99 |
| Rows on the screen | the first begins at y = 12 (11.5 to 12.5), the last at y = 172 (171.5 to 172.5): gap 40.0 pixels, between 39.0 and 41.0 (from 24 answers: 1 against it, 17 times no difference) | the library has a gap of 40 |
| Other screen on the whole screen | 800 x 100 pixels, it begins at x = -0 (-0.5 to 0.5, from 12 answers) and y = 380 (379.5 to 380.5, from 12 answers) |  |
| Gaps | not measured |  |
| Library (Stream Deck +) | draws the keys right |  |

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
| 0x08 | `080204780078002003E001040500000400200364000000000000000000000000` | x.x. ......... .d |
| 0x03 | `0300000000000000000000000000000000000000000000000000000000000000` |  |
| 0x07 | `070C1E08A020322E302E332E3100000000000000000000000000000000000000` |  2.0.3.1 |
| 0x05 | `050C1E08A020322E302E332E3100000000000000000000000000000000000000` |  2.0.3.1 |
| 0x04 | `040CB1B05D32322E302E302E3000000000000000000000000000000000000000` | ]22.0.0.0 |
| 0x06 | `060C454C31384C31413036313034000000000000000000000000000000000000` | EL18L1A06104 |
| 0x09 | `0904000200090000000000000000000000000000000000000000000000000000` |  |
| 0x0A | `0A04000000000000000000000000000000000000000000000000000000000000` |  |
| 0x0B | `0B02100100000000000000000000000000000000000000000000000000000000` |  |
| 0x0C | `0C08000000000000000000000000000000000000000000000000000000000000` |  |

## Input reports that are no key reports

```
47 reports that begin with 0103, for example:
  010305000001000000000000000000000000000000000000
  010305000000000000000000000000000000000000000000
  010305000101000000000000000000000000000000000000
  010305000102000000000000000000000000000000000000
  0103050001FD000000000000000000000000000000000000
  0103050001FF000000000000000000000000000000000000
  010305000000010000000000000000000000000000000000
  010305000100020000000000000000000000000000000000
  010305000100030000000000000000000000000000000000
  010305000100040000000000000000000000000000000000
  010305000100FA0000000000000000000000000000000000
  010305000100FC0000000000000000000000000000000000
32 reports that begin with 0102, for example:
  01020E000300DB0021003101280000000000000000000000
  01020E000300C702590047024D0000000000000000000000
  01020E000300C200410019013C0000000000000000000000
  01020E00030081024A0025024A0000000000000000000000
  01020E00010161014B000000000000000000000000000000
  01020E0001018E001D000000000000000000000000000000
  01020E000101F30145000000000000000000000000000000
  01020E000101C8001A000000000000000000000000000000
  01020E0001016B0241000000000000000000000000000000
  01020E000101A20026000000000000000000000000000000
  01020E0001010B032B000000000000000000000000000000
  01020E000101790044000000000000000000000000000000
```

## Report descriptor

```
050C0901A10185010A00FF150025FF3500450065005500750896FF01810285020A00FF96FF039102850325014501750195F8B1038507B1038505B1038504B1038506B1038508B1038509B103850AB103850BB103850CB103C100
```
