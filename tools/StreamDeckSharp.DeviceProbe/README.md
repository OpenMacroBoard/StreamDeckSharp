# DeviceProbe

Finds out how a Stream Deck works and writes it down. It is for devices the library does not know yet, and
for the ones it supports without anybody having tried them (see
[doc/DeviceAssumptions.md](../../doc/DeviceAssumptions.md)).

It needs no administrator rights and records no USB traffic. It only uses commands that Elgato documents for
some Stream Deck, changes nothing for good (never the firmware, no stored images) and sends nothing anywhere.

## Run it

1. Close the Elgato Stream Deck software.
2. In the root of this repository:

   ```
   dotnet run --project tools/StreamDeckSharp.DeviceProbe
   ```

3. Do what it says. After the first minute you only look at the device and press its keys. Above every
   instruction the console has the name of the test and why it is done.
4. Attach the two files of the folder `probe-...` it writes to an
   [issue](https://github.com/OpenMacroBoard/StreamDeckSharp/issues). The serial number of the device is only
   in them if you said so.

On Linux your user needs access to the hidraw device of the Stream Deck (a udev rule for the vendor ID `0fd9`, or run it as root).

## What it does, in this order

Each step only uses what the steps before it found out.

| Step | Where you look | What it finds out |
| --- | --- | --- |
| Reading | nowhere | What the operating system knows: vendor and product ID, name, lengths of the reports, the report descriptor. The feature reports of the device are read at the very end. |
| Every key | computer | You press every key once, and the computer counts the different keys it saw. That shows that the device is heard, and whether all of its keys are. Nothing is asked of the device before this step. |
| Corners | computer | You press the four keys in the corners. That gives the number of columns and rows, where the keys are in an input report and how the device numbers them. |
| Any image | computer | One key is made pink with each way to send images that the library knows, until you see it all over that key. The console says which way is tried and which one worked. Only one image is sent for each try, and no other command before one has worked: nobody knows what a device does with reports it does not understand. Devices that take long reports get the way of the first Stream Deck first. |
| Orientation | device | The keys show the letter F turned and mirrored in all eight ways. You press the one that is right. From here on the keys have texts. |
| Image size | device | The keys show images of different sizes. You press the one that fits. |
| Key numbers | device | You press the key that says PRESS, a few times. That checks that images go to the key that reports the press. |
| Colors, brightness, logo | device | Yes or no for each. |
| Other buttons (if the key reports have more buttons than the device has keys) | device | You touch or press everything that is not a key and not a dial, like the two touch buttons of the Neo, from left to right. A key counts what was seen. The report has their numbers in the key reports. |
| Lights of the other buttons | device | The buttons you just used are given a color with "Fill Button with Color": the first red, the second green, the third blue. You say whether they light up like that. After that they are made dark again. |
| Other input | device | You turn, push and touch everything else that is not a key. All reports are kept. |
| Other screens | device | A touch strip or info screen is filled with the commands of the Stream Deck +, + XL and Neo. The size the device gives in report `0x08` is tried first. |
| Other screen orientation | device | The screen that was filled shows `LCD`. `TURN IT` shows it turned or mirrored in another way, until you press `READS WELL`. The way the images of the keys are turned comes first. |
| Whole screen | device | Most devices have one screen behind all keys. The probe sends one image for all of it (command `0x08` of the main protocol), in the sizes it knows. If all keys turn green with white arrows, you press the key in the corner the arrows point to, which also says how such an image is turned. The arrows are all over the screen, because the keys are not at the same place on every screen: the Neo and the + have more below them. |
| Keys on the screen (optional, if the whole screen works) | device | The exact test for the gaps. A line is drawn on the whole screen, over a column or a row of keys. On the key with the gray frame its part is drawn again as a key image, in two ways. `OTHER` switches between the two, `TAKE` takes the one that is more exactly in line with the keys next to it, `SAME` says you see no difference. Before that, each place is found roughly, because a device can have more on its screen than keys: the screen is white on one side and black on the other, and you say whether the keys show `MORE WHITE` or `MORE BLACK`, about six times. Then about 12 questions for each of four places: the first and the last column, the first and the last row. The report says where they begin on the screen, and the gap that follows from it (the average, if the gaps of a device are not all the same). After that, `EVERY KEY` measures the columns and rows in between too, with about 8 questions for each, and the report lists where each begins and every single gap. |
| Other screen on the whole screen (optional, if both work) | device | A strip like the one of the Stream Deck + is a part of the whole screen. Where it begins is measured like the keys: first roughly with `MORE WHITE` and `MORE BLACK`, then with a line on the whole screen that is drawn again on one half of the strip. That needs a screen that takes the command for a part of it (`0x0C`) and images that are not turned. Any other screen, like the info screen of the Neo, is found without lines: the whole screen is white up to a place, and you say whether the other screen shows `SOME WHITE` or is `ALL BLACK`, about 25 times. The report says which pixels of the whole screen are seen there, good to about a pixel. |
| Gaps by eye (optional) | device | Works on every device, also after the exact test: both are offered, none replaces the other. About 25 small questions for each direction. The device shows one or a few lines that run from key to key, drawn in two ways, each for another width of the gap. `OTHER` switches between the two, `TAKE` takes the one you see if its lines go on straighter behind the gaps, `SAME` says you see no difference. The two widths come closer with every answer; the questions differ in the keys they use, in how many gaps the lines cross and in the lines themselves. A wrong answer now and then does no harm. When you can no longer tell the two apart, a few more questions follow, and the report gives the gap with the range in which it is. You never type a number and never move anything. |
| Library | device | If the library knows the device: it draws numbers on the keys the way an application would, and you say whether they are right. |

Every question on the device has a key for "can't tell" (`?` or `NONE`). Nothing on the device changes by
itself: what a question is about (the logo, a darker screen) only happens when you press the key for it, and
after the keys changed, presses are ignored for a moment. Where the device did something
for a moment, a key to see it `AGAIN`. There is no time limit, and nothing but a key you pressed is taken as
an answer. ESC on the keyboard ends the run; what was found out until then is written down.

## The report

`report.md` is for reading, `report.json` has the same for programs. A note that begins with `DIFFERENT`
marks where the device is not what it says about itself, or not what the library has for it.

The rows "Images", "Image size" and "Image orientation" are what a driver in `Hardware.cs` needs. The
orientation is what has to be done to an image *before* the named driver gets it: `HidComDriverStreamDeckJpeg`
with `Rotation = None` sends it as it is, `HidComDriverStreamDeckMini` always turns and flips it itself.

## If a text or a step is not clear

Then that is a bug of this tool. Please report it.
