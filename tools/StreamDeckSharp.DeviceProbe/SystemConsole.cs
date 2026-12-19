using System;
using System.IO;
using System.Threading;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// The console window: only the current instruction is on it.
/// </summary>
internal sealed class SystemConsole : IProbeConsole
{
    /// <summary>
    /// Waits until one of some keys is pressed on the keyboard.
    /// </summary>
    public static ConsoleKey WaitFor(params ConsoleKey[] keys)
    {
        while (true)
        {
            var key = Console.ReadKey(true).Key;

            if (Array.IndexOf(keys, key) >= 0)
            {
                return key;
            }
        }
    }

    public void Say(string text)
    {
        try
        {
            Console.Clear();
        }
        catch (IOException)
        {
            // The output goes to a file: nothing to clear.
        }

        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine(text);
        Console.ResetColor();
    }

    public bool TryReadKey(out ConsoleKey key)
    {
        if (Console.IsInputRedirected || !Console.KeyAvailable)
        {
            key = default;
            return false;
        }

        key = Console.ReadKey(true).Key;
        return true;
    }

    public void Wait(TimeSpan time)
    {
        Thread.Sleep(time);
    }
}
