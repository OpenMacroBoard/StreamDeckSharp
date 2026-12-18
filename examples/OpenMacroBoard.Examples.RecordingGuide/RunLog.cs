using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// The log of a run: one JSON object per line, each with the time (UTC, from the clock the
/// USB capture also uses), the task it belongs to and what happened.
/// </summary>
internal sealed class RunLog : IDisposable
{
    private readonly Lock gate = new();
    private readonly StreamWriter writer;
    private readonly DateTime start = DateTime.UtcNow;

    public RunLog(string file)
    {
        writer = new StreamWriter(file) { AutoFlush = true };
    }

    /// <summary>
    /// The number of the task that is running, 0 between tasks.
    /// </summary>
    public int Task { get; set; }

    public void Write(string kind, params (string Name, object Value)[] data)
    {
        var now = DateTime.UtcNow;

        var entry = new Dictionary<string, object>
        {
            ["utc"] = now.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", CultureInfo.InvariantCulture),
            ["t"] = Math.Round((now - start).TotalSeconds, 3),
            ["task"] = Task,
            ["kind"] = kind,
        };

        foreach (var (name, value) in data)
        {
            entry[name] = value;
        }

        var line = JsonSerializer.Serialize(entry);

        lock (gate)
        {
            writer.WriteLine(line);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            writer.Dispose();
        }
    }
}
