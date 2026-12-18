using System.Collections.Generic;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// The tasks of a run in which the Elgato software drives the device. This program only
/// says what to do and notes when it was done; it does not talk to the device.
/// </summary>
internal static class ElgatoTasks
{
    public static IReadOnlyList<GuideTask> Create()
    {
        return
        [
            new(101, "Start the Elgato software", null, Start),
            new(102, "Versions shown by the software", null, Versions),
            new(103, "Brightness", null, Brightness),
            new(104, "Custom key images", null, KeyImages),
            new(105, "Press keys", null, PressKeys),
            new(106, "Switch pages", null, Pages),
            new(107, "Dials (devices with dials)", null, Dials),
            new(108, "Touch strip (devices with one)", null, TouchStrip),
            new(109, "Info screen and touch buttons (Neo)", null, Neo),
            new(110, "Sleep", null, Sleep),
            new(111, "Quit the Elgato software", null, Quit),
        ];
    }

    private static void Start(Guide guide)
    {
        guide.Do("Start the Elgato Stream Deck software and wait until the device shows its keys.");
        guide.Ask("elgato-shows-keys", "What does the device show now?", "its keys", "the logo", "nothing");
    }

    private static void Versions(Guide guide)
    {
        guide.Do("Open the settings of the software and look for the page of the device (firmware version, serial number).");
        guide.AskText("elgato-firmware", "Firmware version shown for the device");
        guide.AskText("elgato-serial", "Serial number shown for the device");
        guide.AskText("elgato-app-version", "Version of the Elgato software (About)");
    }

    private static void Brightness(Guide guide)
    {
        guide.Do("Set the brightness of the device to the LOWEST value.");
        guide.Do("Set the brightness to the HIGHEST value.");
        guide.Do("Set the brightness to about the MIDDLE.");
        guide.AskText("elgato-brightness", "Which value does the software show for the middle setting, if any");
    }

    private static void KeyImages(Guide guide)
    {
        guide.Say("The folder \"images\" of this recording has files for this task.");
        guide.Do("Put any action on the top left key and set its icon to the file key-orientation.png. Remove its title if it has one.");
        guide.Ask("elgato-orientation", "The key should show an F in a white frame, RED square at the top left. How does it look?", "correct", "upside down", "mirrored", "different");

        guide.Do("Set the icon of the same key to key-red.png.");
        guide.Do("Set the icon of the same key to key-green.png.");
        guide.Do("Set the icon of the same key to key-blue.png.");
        guide.Do("Put an action with the icon key-orientation.png on the LAST key (bottom right).");
    }

    private static void PressKeys(Guide guide)
    {
        guide.Do("Press and release the top left key of the device.");
        guide.Do("Press and release the bottom right key of the device.");
        guide.Do("Hold the top left key, press and release the key right of it, release the top left key.");
    }

    private static void Pages(Guide guide)
    {
        guide.Do("Create a second page (or a second profile) in the software and switch to it, so all keys change.");
        guide.Do("Switch back to the first page.");
    }

    private static void Dials(Guide guide)
    {
        if (!guide.Do("Devices with dials only (otherwise S): put any action on dial 1 (the left one), for example a volume action."))
        {
            return;
        }

        guide.Do("Turn dial 1 exactly three clicks clockwise.");
        guide.Do("Turn dial 1 exactly three clicks counterclockwise.");
        guide.Do("Push and release dial 1.");
        guide.Do("Turn dial 1 slowly exactly ONE FULL turn clockwise.");
    }

    private static void TouchStrip(Guide guide)
    {
        if (!guide.Do("Devices with a touch strip only (otherwise S): tap the strip above dial 1."))
        {
            return;
        }

        guide.Do("Touch the strip above dial 1 and hold for two seconds.");
        guide.Do("Swipe over the strip from left to right, then from right to left.");
        guide.Do("If the software lets you set a background image for the strip: set it to strip-800x100.png (Stream Deck +) or strip-1200x100.png (+ XL). Otherwise S.");
        guide.Ask("elgato-strip", "How does the strip show that image?", "correct", "upside down", "mirrored", "not set");
    }

    private static void Neo(Guide guide)
    {
        if (!guide.Do("Stream Deck Neo only (otherwise S): touch the LEFT touch button below the keys, then the RIGHT one."))
        {
            return;
        }

        guide.AskText("elgato-neo-lights", "What did the lights of the two touch buttons do (colors, when)");
        guide.Do("Change what the info screen shows (for example time and date, or the page number).");
        guide.AskText("elgato-neo-screen", "What does the info screen show now");
    }

    private static void Sleep(Guide guide)
    {
        if (!guide.Do("If the software has a sleep setting for the device: set it to the shortest time and wait until the device goes dark. Otherwise S."))
        {
            return;
        }

        guide.Do("Wake the device (press a key or move the mouse, whatever it needs).");
        guide.AskText("elgato-sleep", "What woke the device");
        guide.Do("Set the sleep setting back to what it was.");
    }

    private static void Quit(Guide guide)
    {
        guide.Do("Quit the Elgato software completely (icon next to the clock, Quit).");
        guide.Ask("elgato-after-quit", "What does the device show now?", "the logo", "the last keys", "nothing");
    }
}
