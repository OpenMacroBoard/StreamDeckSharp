using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// Writes what a run found out: report.md for people, report.json for programs.
/// </summary>
internal static class ReportWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>
    /// Writes both files into a new folder.
    /// </summary>
    /// <returns>The folder.</returns>
    public static string Write(ProbeReport report, string parentFolder, string timestamp)
    {
        var folder = Path.Combine(parentFolder, $"probe-{report.Facts.VendorId:x4}-{report.Facts.ProductId:x4}-{timestamp}");
        Directory.CreateDirectory(folder);

        File.WriteAllText(Path.Combine(folder, "report.md"), ToMarkdown(report));
        File.WriteAllText(Path.Combine(folder, "report.json"), JsonSerializer.Serialize(report, JsonOptions));

        return folder;
    }

    public static string ToMarkdown(ProbeReport report)
    {
        var facts = report.Facts;
        var known = facts.KnownToLibraryAs.Length == 0 ? "not known" : Cell(facts.KnownToLibraryAs);

        var lines = new List<string>
        {
            $"# Device probe: {Cell(facts.ProductName)} ({facts.VendorId:x4}:{facts.ProductId:x4})",
            string.Empty,
            $"Written by {report.Tool}, {report.StartedUtc}, on {report.OperatingSystem}.",
            string.Empty,
            "## What the device says about itself",
            string.Empty,
            "| | |",
            "|---|---|",
            $"| Vendor ID, product ID | `0x{facts.VendorId:X4}`, `0x{facts.ProductId:X4}` |",
            $"| Product name | {Cell(facts.ProductName)} |",
            $"| Manufacturer | {Cell(facts.Manufacturer)} |",
            $"| Device release | {Cell(facts.DeviceRelease)} |",
            $"| Serial number (USB) | {Cell(facts.UsbSerialNumber)} |",
            $"| Longest input report | {facts.InputReportLength} bytes |",
            $"| Longest output report | {facts.OutputReportLength} bytes |",
            $"| Longest feature report | {facts.FeatureReportLength} bytes |",
            $"| Known to the library as | {known} |",
        };

        if (facts.UnitInformation is { } unit)
        {
            var other = unit.WindowWidth > 0 ? $", other screen {unit.WindowWidth} x {unit.WindowHeight}" : string.Empty;
            lines.Add($"| Unit information (report 0x08) | {unit.Columns} columns, {unit.Rows} rows, keys {unit.KeyWidth} x {unit.KeyHeight}, screen {unit.ScreenWidth} x {unit.ScreenHeight}{other} |");
        }

        lines.AddRange([string.Empty, "## What was found out", string.Empty, "| What | Result | Note |", "|---|---|---|"]);
        lines.AddRange(report.Findings.Select(f => $"| {Cell(f.Step)} | {Cell(f.Result)} | {Cell(f.Note)} |"));

        lines.AddRange([string.Empty, "## Reports in the report descriptor", string.Empty]);
        lines.AddRange(facts.Reports.DefaultIfEmpty("(not available)").Select(r => $"- {r}"));

        lines.AddRange([string.Empty, "## Feature reports as read", string.Empty, "| ID | Bytes | As text |", "|---|---|---|"]);
        lines.AddRange(facts.FeatureReports.Select(FeatureRow));

        lines.AddRange([string.Empty, "## Input reports that are no key reports", string.Empty, "```"]);
        lines.AddRange(report.OtherInputReports.DefaultIfEmpty("(none)"));

        lines.AddRange(["```", string.Empty, "## Report descriptor", string.Empty, "```", facts.ReportDescriptor, "```", string.Empty]);

        return string.Join("\n", lines);
    }

    private static string FeatureRow(FeatureReading reading)
    {
        var bytes = reading.Error.Length > 0 ? $"could not be read: {reading.Error}" : $"`{reading.Bytes}`";
        return $"| {reading.ReportId} | {Cell(bytes)} | {Cell(reading.Text)} |";
    }

    private static string Cell(string value)
    {
        return value.Replace("|", "\\|").Replace("\r", string.Empty).Replace("\n", " ");
    }
}
