using System;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// The colors of the console: everything is soft gray, and only what the user has to answer
/// or to do now is bright white, so it is found at a glance.
/// </summary>
internal static class Screen
{
    private const ConsoleColor Soft = ConsoleColor.DarkGray;
    private const ConsoleColor Bright = ConsoleColor.White;

    /// <summary>
    /// Switches the console to the soft color. <see cref="Reset"/> gives the colors back.
    /// </summary>
    public static void Start()
    {
        Console.ForegroundColor = Soft;
    }

    public static void Reset()
    {
        Console.ResetColor();
    }

    /// <summary>
    /// Removes everything, so only what matters now is on the screen.
    /// </summary>
    public static void Clear()
    {
        // There is no screen to clear when the output goes to a file.
        if (!Console.IsOutputRedirected)
        {
            Console.Clear();
        }
    }

    /// <summary>
    /// Writes a question or an instruction, without ending the line.
    /// </summary>
    public static void WriteBright(string text)
    {
        Console.ForegroundColor = Bright;
        Console.Write(text);
        Console.ForegroundColor = Soft;
    }

    /// <summary>
    /// Writes a question or an instruction.
    /// </summary>
    public static void WriteLineBright(string text)
    {
        WriteBright(text);
        Console.WriteLine();
    }
}
