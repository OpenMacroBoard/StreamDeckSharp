using System;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// The window on the computer. The probe uses it as little as it can: as soon as the device
/// shows images and its keys are known, the person looks at the device.
/// </summary>
internal interface IProbeConsole
{
    /// <summary>
    /// Shows the one thing the person has to do now, in place of what was shown before.
    /// </summary>
    void Say(string text);

    /// <summary>
    /// Returns a key that was pressed on the keyboard since the last call, without waiting.
    /// </summary>
    bool TryReadKey(out ConsoleKey key);

    /// <summary>
    /// Lets time pass, so the person can see what the device does.
    /// </summary>
    void Wait(TimeSpan time);
}
