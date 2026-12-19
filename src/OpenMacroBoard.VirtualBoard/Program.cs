using CommandLine;
using System;
using System.Diagnostics;
using System.Net;
using System.Threading.Tasks;

namespace OpenMacroBoard.VirtualBoard;

internal static class Program
{
    internal static bool TryCreateSettings(CommandLineOptions options, out VirtualBoardSettings settings, out string error)
    {
        settings = new VirtualBoardSettings { DeviceName = string.Empty };

        if (options.KeysX <= 0 || options.KeysY <= 0 || options.KeysX * options.KeysY > ushort.MaxValue)
        {
            error = "The key counts (--keysx, --keysy) must be at least 1.";
            return false;
        }

        if (options.KeySize <= 0 || options.KeySize > 1024 || options.KeyGap < 0 || options.KeyGap > 1024)
        {
            error = "The key size (--keysize) must be 1 to 1024 and the gap (--keygap) 0 to 1024.";
            return false;
        }

        if (options.Dials < 0 || options.Dials > 32 || options.TouchStrip < 0 || options.TouchStrip > 1024)
        {
            error = "The number of dials (--dials) must be 0 to 32 and the height of the touch strip (--touch-strip) 0 to 1024.";
            return false;
        }

        if (!TryApplyPreset(options, out error))
        {
            return false;
        }

        if (!IPAddress.TryParse(options.BindingIpAddress ?? "127.0.0.1", out var bindAddress))
        {
            error = $"'{options.BindingIpAddress}' (--binding) is not an IP address.";
            return false;
        }

        var boardPort = options.Port ?? VirtualBoardSettings.DefaultBoardPort;
        var webPort = options.WebPort ?? boardPort + VirtualBoardSettings.WebPortOffset;

        if (webPort > ushort.MaxValue)
        {
            error = $"The default port of the page ({webPort}) is not valid. Set it with --web-port.";
            return false;
        }

        settings = new VirtualBoardSettings
        {
            DeviceName = options.DeviceName ?? $"Virtual Board - {options.KeysX}x{options.KeysY}",
            BindAddress = bindAddress,
            BoardPort = boardPort,
            WebPort = (ushort)webPort,
            KeysX = options.KeysX,
            KeysY = options.KeysY,
            KeySize = options.KeySize,
            KeyGap = options.KeyGap,
            Dials = options.Dials,
            TouchStripHeight = options.TouchStrip,
            InfoScreenWithTouchButtons = IsPreset(options, "neo"),
            ShowBoardEndpoint = !options.HideIpTitleBar,
        };

        error = string.Empty;
        return true;
    }

    private static bool IsPreset(CommandLineOptions options, string name)
    {
        return string.Equals(options.Preset, name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A preset replaces the options for keys, dials and touch strip. The numbers are close to those
    /// of the devices the presets are named after. The virtual board has one gap for columns
    /// and rows, so the plus preset uses the gap between the columns of the device.
    /// </summary>
    private static bool TryApplyPreset(CommandLineOptions options, out string error)
    {
        error = string.Empty;

        if (string.IsNullOrEmpty(options.Preset))
        {
            return true;
        }

        if (IsPreset(options, "plus"))
        {
            (options.KeysX, options.KeysY, options.KeySize, options.KeyGap) = (4, 2, 120, 99);
            (options.Dials, options.TouchStrip) = (4, 100);
        }
        else if (IsPreset(options, "plus-xl"))
        {
            (options.KeysX, options.KeysY, options.KeySize, options.KeyGap) = (9, 4, 112, 31);
            (options.Dials, options.TouchStrip) = (6, 100);
        }
        else if (IsPreset(options, "neo"))
        {
            (options.KeysX, options.KeysY, options.KeySize, options.KeyGap) = (4, 2, 96, 30);
            (options.Dials, options.TouchStrip) = (0, 0);
        }
        else
        {
            error = $"'{options.Preset}' (--preset) is not known. Use plus, plus-xl or neo.";
            return false;
        }

        return true;
    }

    private static async Task<int> Main(string[] args)
    {
        // The parser prints the help or the errors itself.
        var parsed = Parser.Default.ParseArguments<CommandLineOptions>(args);

        if (parsed.Tag != ParserResultType.Parsed)
        {
            return 1;
        }

        if (!TryCreateSettings(parsed.Value, out var settings, out var error))
        {
            await Console.Error.WriteLineAsync(error);
            return 1;
        }

        await using var app = await VirtualBoardApp.StartAsync(settings);

        Console.WriteLine(settings.DeviceName);
        Console.WriteLine($"  Board (for applications, SocketIO): {app.BoardEndpoint}");
        Console.WriteLine($"  Page (open it in a browser):        {app.PageUrl}");
        Console.WriteLine("Press Ctrl+C to stop.");

        if (parsed.Value.OpenBrowser)
        {
            OpenInBrowser(app.PageUrl);
        }

        await app.WaitForShutdownAsync();
        return 0;
    }

    private static void OpenInBrowser(Uri pageUrl)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(pageUrl.ToString()) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            Console.WriteLine("The browser could not be opened. Open the page yourself.");
        }
    }
}
