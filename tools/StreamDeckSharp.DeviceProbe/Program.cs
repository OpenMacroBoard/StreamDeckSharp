using HidSharp;
using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// Finds out how a Stream Deck works and writes it down, for devices the library does not
/// know yet and to check the ones it knows. It needs no special rights and records no USB traffic.
/// </summary>
internal static class Program
{
    private const int ElgatoVendorId = 0x0FD9;

    private static int Main()
    {
        var console = new SystemConsole();

        if (Console.IsInputRedirected)
        {
            Console.WriteLine("This program asks questions and needs a console window with a keyboard.");
            return 2;
        }

        var devices = DeviceList.Local.GetHidDevices(ElgatoVendorId).ToList();

        if (devices.Count == 0)
        {
            console.Say("No Elgato device found.\n\nPlug it in, close the Elgato Stream Deck software, and start this program again.");
            return 1;
        }

        console.Say(
            "This program finds out how a Stream Deck works.\n\n" +
            "It shows test pictures on the device, changes its brightness and reads its keys.\n" +
            "It changes nothing for good: afterwards the device is as it was.\n" +
            "It sends nothing anywhere. It writes a report into a folder next to it, and you decide who gets it.\n\n" +
            "Close the Elgato Stream Deck software now, if it runs.\n\n" +
            "ENTER: start.    ESC: quit."
        );

        if (SystemConsole.WaitFor(ConsoleKey.Enter, ConsoleKey.Escape) == ConsoleKey.Escape)
        {
            return 0;
        }

        var device = devices[0];

        if (devices.Count > 1)
        {
            var list = string.Join("\n", devices.Take(9).Select((d, index) => $"{index + 1}: {Name(d)} ({d.VendorID:x4}:{d.ProductID:x4})"));
            console.Say($"Which device? Press its number.\n\n{list}");

            var numbers = Enumerable.Range(0, Math.Min(9, devices.Count)).Select(i => ConsoleKey.D1 + i).ToArray();
            device = devices[SystemConsole.WaitFor(numbers) - ConsoleKey.D1];
        }

        console.Say(
            "Shall the report have the serial number of the device?\n\n" +
            "It is not needed. Without it nothing in the report says which device it was.\n\n" +
            "N: leave it out.    Y: write it down."
        );

        var includeSerialNumber = SystemConsole.WaitFor(ConsoleKey.Y, ConsoleKey.N) == ConsoleKey.Y;

        ProbeReport report;

        try
        {
            using var target = new HidProbeTarget(device);
            report = new Probe(target, console).Run(includeSerialNumber);
        }
        catch (IOException ex)
        {
            console.Say($"The device could not be used: {ex.Message}\n\nClose the Elgato Stream Deck software and other programs that use the device, then start again.");
            return 1;
        }

        var folder = ReportWriter.Write(report, Directory.GetCurrentDirectory(), DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));

        console.Say(
            (report.Problem.Length == 0 ? "Done." : $"The test could not go on.\n\n{report.Problem}\n\nThat is worth a report too.") +
            $" The report is here:\n\n{folder}\n\n" +
            "report.md is for reading. To help the library support this device, attach both files to an issue:\n" +
            "https://github.com/OpenMacroBoard/StreamDeckSharp/issues"
        );

        return 0;
    }

    private static string Name(HidDevice device)
    {
        try
        {
            return device.GetProductName();
        }
        catch (IOException)
        {
            return "unknown name";
        }
    }
}
