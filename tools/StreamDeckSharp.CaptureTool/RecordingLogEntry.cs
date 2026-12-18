using System;
using System.Text.Json;

namespace StreamDeckSharp.CaptureTool;

/// <summary>
/// One line of the log of a recording (<c>run.jsonl</c>).
/// </summary>
public sealed class RecordingLogEntry
{
    internal RecordingLogEntry(JsonElement json)
    {
        Json = json;
        Utc = json.GetProperty("utc").GetDateTimeOffset();
        Seconds = json.GetProperty("t").GetDouble();
        Task = json.GetProperty("task").GetInt32();
        Kind = json.GetProperty("kind").GetString();
    }

    /// <summary>
    /// Gets the time of the line on the clock of the computer, the clock of the capture.
    /// </summary>
    public DateTimeOffset Utc { get; }

    /// <summary>
    /// Gets the seconds since the start of the run.
    /// </summary>
    public double Seconds { get; }

    /// <summary>
    /// Gets the number of the task the line belongs to, 0 outside of tasks.
    /// </summary>
    public int Task { get; }

    /// <summary>
    /// Gets what the line is, for example <c>event</c>, <c>sent</c>, <c>answer</c> or <c>result</c>.
    /// </summary>
    public string Kind { get; }

    /// <summary>
    /// Gets the whole line.
    /// </summary>
    public JsonElement Json { get; }

    /// <summary>
    /// Returns the text of a property, or null if the line has no such property or it is no text.
    /// </summary>
    public string GetString(string name)
    {
        return Json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    /// <summary>
    /// Returns the number of a property, or null if the line has no such property or it is no whole number.
    /// </summary>
    public int? GetInt32(string name)
    {
        return Json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
    }
}
