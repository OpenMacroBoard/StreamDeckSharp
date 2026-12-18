using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// Records the USB traffic with USBPcap (https://desowin.org/usbpcap/, Windows only): one
/// USBPcapCMD process for each USB root hub, because it is not known in advance which hub
/// the device will be on. The files are reduced to the Elgato device afterwards.
/// </summary>
internal sealed partial class UsbCapture : IUsbCapture, IDisposable
{
    private readonly List<Process> processes = [];
    private readonly List<string> files = [];

    private UsbCapture()
    {
    }

    public IReadOnlyList<string> Files => files;

    public string Description => $"{RunningCount()} USB root hub(s)";

    /// <summary>
    /// Returns the path of USBPcapCMD.exe, or an empty text if USBPcap is not installed.
    /// </summary>
    public static string FindTool()
    {
        if (!OperatingSystem.IsWindows())
        {
            return string.Empty;
        }

        var folders = new[]
        {
            Environment.GetEnvironmentVariable("ProgramFiles"),
            Environment.GetEnvironmentVariable("ProgramW6432"),
            Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
        };

        var candidates = folders
            .Where(folder => !string.IsNullOrEmpty(folder))
            .Select(folder => Path.Combine(folder, "USBPcap", "USBPcapCMD.exe"))
            .Concat((Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Select(folder => Path.Combine(folder, "USBPcapCMD.exe")));

        return candidates.FirstOrDefault(File.Exists) ?? string.Empty;
    }

    public static bool IsElevated()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>
    /// Starts this program again with administrator rights (Windows asks the user).
    /// </summary>
    /// <returns>False if that was not possible or the user said no.</returns>
    public static bool TryRestartElevated()
    {
        var program = Environment.ProcessPath;

        if (program is null)
        {
            return false;
        }

        // Started as "dotnet Program.dll ...": the first argument is the program itself.
        var arguments = Environment.GetCommandLineArgs();
        var isHost = Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        var passOn = isHost ? arguments : arguments.Skip(1);

        var startInfo = new ProcessStartInfo(program)
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = Environment.CurrentDirectory,
        };

        foreach (var argument in passOn)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo);
            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // The user declined.
            return false;
        }
    }

    public static UsbCapture Start(string toolPath, string folder, RunLog log)
    {
        var capture = new UsbCapture();
        var interfaces = ListInterfaces(toolPath);

        if (interfaces.Count == 0)
        {
            // The list could not be read. Root hubs are numbered from 1.
            interfaces = [.. Enumerable.Range(1, 8).Select(i => $@"\\.\USBPcap{i}")];
        }

        foreach (var name in interfaces)
        {
            var file = Path.Combine(folder, $"raw-{name.TrimStart('\\', '.')}.pcap");

            // Nothing is redirected on purpose: with redirected output the tool would get
            // the keyboard input of this console, and "q" would end the capture.
            var startInfo = new ProcessStartInfo(toolPath) { UseShellExecute = false, CreateNoWindow = true };

            foreach (var argument in new[] { "-d", name, "-o", file, "-A", "--inject-descriptors" })
            {
                startInfo.ArgumentList.Add(argument);
            }

            var process = Process.Start(startInfo);

            if (process is not null)
            {
                capture.processes.Add(process);
                capture.files.Add(file);
            }
        }

        // A hub that does not exist ends its process right away.
        Thread.Sleep(1500);

        var running = capture.processes.Count(p => !p.HasExited);
        log.Write("capture-started", ("tool", toolPath), ("interfaces", interfaces.ToArray()), ("running", running));

        return capture;
    }

    public int RunningCount()
    {
        return processes.Count(p => !p.HasExited);
    }

    /// <summary>
    /// Ends the capture. The tool writes every packet to its file at once, so ending the
    /// processes loses nothing.
    /// </summary>
    public void Stop()
    {
        // Let the last packets arrive.
        Thread.Sleep(1500);

        foreach (var process in processes)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(true);
                    process.WaitForExit(5000);
                }
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }

            process.Dispose();
        }

        processes.Clear();
    }

    public void Dispose()
    {
        Stop();
    }

    [GeneratedRegex(@"interface \{value=([^}]+)\}")]
    private static partial Regex InterfacePattern();

    private static List<string> ListInterfaces(string toolPath)
    {
        try
        {
            var startInfo = new ProcessStartInfo(toolPath, "--extcap-interfaces")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
            };

            using var process = Process.Start(startInfo);

            if (process is null)
            {
                return [];
            }

            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(10000);

            return [.. InterfacePattern().Matches(output).Select(match => match.Groups[1].Value)];
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return [];
        }
    }
}
