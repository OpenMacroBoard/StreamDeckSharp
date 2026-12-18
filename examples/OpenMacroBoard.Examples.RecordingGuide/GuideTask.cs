using OpenMacroBoard.SDK;
using System;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// One task of the guide. The number never changes, so a selection like "3,5-7" keeps its
/// meaning; new tasks get new numbers.
/// </summary>
/// <param name="Number">The fixed number of the task.</param>
/// <param name="Title">A few words that say what the task covers.</param>
/// <param name="Applies">Whether a board has what the task needs (null: always).</param>
/// <param name="Run">Runs the task.</param>
internal sealed record GuideTask(int Number, string Title, Func<IMacroBoard, bool> Applies, Action<Guide> Run);
