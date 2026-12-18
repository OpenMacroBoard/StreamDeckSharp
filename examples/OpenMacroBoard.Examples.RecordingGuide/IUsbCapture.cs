using System.Collections.Generic;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// A running recording of the USB traffic.
/// </summary>
internal interface IUsbCapture
{
    /// <summary>
    /// Gets the files the recording is written to. They contain all devices, not only the Stream Deck.
    /// </summary>
    IReadOnlyList<string> Files { get; }

    /// <summary>
    /// Gets a short text for the user that says what is recorded.
    /// </summary>
    string Description { get; }

    /// <summary>
    /// Ends the recording. After that the files are complete.
    /// </summary>
    void Stop();
}
