# Device probe: Stream Deck Mini (0fd9:0063)

Written by StreamDeckSharp.DeviceProbe, 2026-12-18 23:53:02Z, on Microsoft Windows 10.0.26300.

## What the device says about itself

| | |
|---|---|
| Vendor ID, product ID | `0x0FD9`, `0x0063` |
| Product name | Stream Deck Mini |
| Manufacturer | Elgato Systems |
| Device release | 1.0 |
| Serial number (USB) | BL19H1A04724 |
| Longest input report | 17 bytes |
| Longest output report | 1024 bytes |
| Longest feature report | 17 bytes |
| Known to the library as | Stream Deck Mini |

## What was found out

| What | Result | Note |
|---|---|---|
| Keys | 3 columns, 2 rows |  |
| Key reports | one byte for each key, the first at offset 1 |  |
| Key numbers in reports | row by row from the top left, beginning with 0 |  |
| Images | Mini protocol, BMP (HidComDriverStreamDeckMini, which turns and flips every image itself), 80 x 80 pixels |  |
| Image orientation | before it goes to the driver, an image has to be not turned |  |
| Image size | 80 x 80 pixels |  |
| Key numbers for images | the same as in the reports |  |
| Colors | right |  |
| Brightness | works |  |
| Logo | works |  |
| Other input | the device has nothing but keys |  |
| Other screens | not tried: only the main protocol has commands for them |  |
| Whole screen image | not tried: only the main protocol has a command for it, and the test needs two rows and two columns |  |
| Gap between columns | 27 pixels, between 25 and 28.5 (from 23 answers: 5 against it, 2 times no difference) | the library has 32 |
| Gap between rows | 29 pixels, between 28.5 and 30.5 (from 22 answers: 5 against it, 0 times no difference) | the library has 32 |
| Library (Stream Deck Mini) | draws the keys right |  |

## Reports in the report descriptor

- Input report 0x01, 17 bytes
- Output report 0x02, 1024 bytes
- Feature report 0x03, 17 bytes
- Feature report 0x04, 17 bytes
- Feature report 0x05, 17 bytes
- Feature report 0x07, 17 bytes
- Feature report 0x0B, 17 bytes
- Feature report 0xA0, 17 bytes
- Feature report 0xA1, 17 bytes
- Feature report 0xA2, 17 bytes
- Feature report 0xA3, 17 bytes

## Feature reports as read

| ID | Bytes | As text |
|---|---|---|
| 0x03 | `0300000000424C31394831413034373234` | BL19H1A04724 |
| 0x04 | `0400000000322E30332E30303100000000` | 2.03.001 |
| 0x05 | `0500000000000000000000000000000000` |  |
| 0x07 | `0700000000000000000000000000000000` |  |
| 0x0B | `0B00000000000000000000000000000000` |  |
| 0xA0 | `A090190B00322E30322E30303000000000` | 2.02.000 |
| 0xA1 | `A1606E3100322E30332E30303100000000` | `n1.2.03.001 |
| 0xA2 | `A274E43000322E30322E30303100000000` | t.0.2.02.001 |
| 0xA3 | `A304000000000000000000000000000000` |  |

## Input reports that are no key reports

```
(none)
```

## Report descriptor

```
050C0901A101850105090901150025FF35004500650055007508950181022501450175019578810385020A00FF25FF4500750896FF03910285032501450175019580B1038504B1038505B1038507B103850BB10385A0B10385A1B10385A2B10385A3B103C100
```
