# Device probe: Stream Deck (0fd9:0060)

Written by StreamDeckSharp.DeviceProbe, 2026-12-18 23:40:46Z, on Microsoft Windows 10.0.26300.

## What the device says about itself

| | |
|---|---|
| Vendor ID, product ID | `0x0FD9`, `0x0060` |
| Product name | Stream Deck |
| Manufacturer | Elgato Systems |
| Device release | 1.0 |
| Serial number (USB) |  |
| Longest input report | 17 bytes |
| Longest output report | 8191 bytes |
| Longest feature report | 17 bytes |
| Known to the library as | Stream Deck |
| Unit information (report 0x08) | 0 columns, 0 rows, keys 0 x 0, screen 0 x 0 |

## What was found out

| What | Result | Note |
|---|---|---|
| Keys | 5 columns, 3 rows |  |
| Key reports | one byte for each key, the first at offset 1 |  |
| Key numbers in reports | top left is 4, next column -1, next row +5 |  |
| Images | protocol of the first Stream Deck, BMP (HidComDriverStreamDeck, which turns every image by 180 degrees itself), 72 x 72 pixels |  |
| Image orientation | before it goes to the driver, an image has to be not turned |  |
| Image size | 72 x 72 pixels | DIFFERENT: the device says 0 x 0 in report 0x08 |
| Key numbers for images | the same as in the reports |  |
| Colors | right |  |
| Brightness | works |  |
| Logo | works |  |
| Other input | the device has nothing but keys |  |
| Other screens | not tried: only the main protocol has commands for them |  |
| Whole screen image | not tried: only the main protocol has a command for it, and the test needs two rows and two columns |  |
| Gap between columns | 25 pixels, between 24 and 26.5 (from 25 answers: 6 against it, 0 times no difference) | the library has 30 |
| Gap between rows | 26 pixels, between 24.5 and 26.5 (from 25 answers: 6 against it, 0 times no difference) | the library has 30 |
| Library (Stream Deck) | draws the keys right |  |

## Reports in the report descriptor

- Input report 0x01, 17 bytes
- Input report 0xA0, 17 bytes
- Input report 0xA1, 17 bytes
- Output report 0x02, 8191 bytes
- Feature report 0x07, 17 bytes
- Feature report 0x08, 17 bytes
- Feature report 0x09, 17 bytes
- Feature report 0x0A, 17 bytes
- Feature report 0x0B, 17 bytes
- Feature report 0xA3, 17 bytes
- Feature report 0x03, 17 bytes
- Feature report 0x04, 17 bytes
- Feature report 0x05, 17 bytes
- Feature report 0x06, 17 bytes

## Feature reports as read

| ID | Bytes | As text |
|---|---|---|
| 0x08 | `0800000000000000000000000000000000` |  |
| 0x07 | `0800000000000000000000000000000000` |  |
| 0x09 | `0800000000000000000000000000000000` |  |
| 0x0A | `0800000000000000000000000000000000` |  |
| 0x0B | `0800000000000000000000000000000000` |  |
| 0xA3 | `A304000000000000000000000000000000` |  |
| 0x03 | `0355AAD303010000000000000000000000` | U |
| 0x04 | `0455AAD404312E302E3139313230330000` | U...1.0.191203 |
| 0x05 | `0455AAD404312E302E3139313230330000` | U...1.0.191203 |
| 0x06 | `0455AAD404312E302E3139313230330000` | U...1.0.191203 |

## Input reports that are no key reports

```
(none)
```

## Report descriptor

```
050C0901A101850105090901150025FF35004500650055007508950181022501450175019578810385A00A00FF25FF450075089510810285A10A00FF810285020A00FF96FE1F910285072501450175019580B10385080900A1000A00FF9501B104957FB10385099580B103850AB103850BB10385A3B1038503C1000900A1000A00FF25FF450075089510B1028504C1000900A1000A00FFB1028505C1000900A1000A00FFB1028506C1000900A1000A00FF9501B1022501450175019578B103C100C100
```
