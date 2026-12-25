// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>An output of the round trip for the open check.</summary>
/// <param name="Corpus">The ID of the corpus file that was loaded.</param>
/// <param name="Format">The format, as the corpus manifest names it.</param>
/// <param name="Content">The saved file.</param>
/// <param name="Slides">The number of its slides.</param>
public sealed record RoundTripOutput(string Corpus, string Format, byte[] Content, int Slides);

/// <summary>
/// Sends outputs of the round trip to the open check of <c>tools/reference-render</c>, which opens them in PowerPoint, and turns its answer into results of the round-trip
/// harness (T36.15.05, FR-TST-097). A damaged control file goes with them: a run in which PowerPoint opens that file cannot find a repair, and fails.
/// </summary>
public static class PowerPointOpenCheck
{
    /// <summary>The environment variable with the path of <c>powersharp-reference-render.dll</c>. It is set where PowerPoint is: on the reference runner.</summary>
    public const string CommandVariable = "POWERSHARP_REFERENCE_RENDER";

    /// <summary>The name of the control file in results.</summary>
    public const string ControlName = "control-damaged.pptx";

    /// <summary>Writes the outputs, the control file and the list for the tool.</summary>
    /// <param name="outputs">The outputs.</param>
    /// <param name="folder">An empty folder.</param>
    /// <returns>The list.</returns>
    public static OpenCheckList Write(IReadOnlyList<RoundTripOutput> outputs, string folder)
    {
        ArgumentNullException.ThrowIfNull(outputs);
        _ = Directory.CreateDirectory(folder);
        List<OpenCheckItem> items = [];
        void Add(string name, RoundTripOutput output, byte[] content, bool isControl)
        {
            File.WriteAllBytes(Path.Combine(folder, name), content);
            items.Add(new OpenCheckItem(name, output.Corpus, output.Format, Convert.ToHexStringLower(SHA256.HashData(content)), output.Slides, isControl));
        }

        foreach (RoundTripOutput output in outputs)
        {
            Add(string.Create(CultureInfo.InvariantCulture, $"output-{items.Count + 1:D4}.{output.Format}"), output, output.Content, isControl: false);
        }

        if (outputs.FirstOrDefault(static output => output is { Format: "pptx", Slides: > 0 }) is { } first)
        {
            Add(ControlName, first, Damage(first.Content), isControl: true);
        }

        OpenCheckList list = new(items);
        File.WriteAllText(Path.Combine(folder, OpenCheckList.FileName), list.ToJson());
        return list;
    }

    /// <summary>Runs the tool on a folder that <see cref="Write"/> filled.</summary>
    /// <param name="tool">The path of <c>powersharp-reference-render.dll</c>.</param>
    /// <param name="repositoryRoot">The root of the repository.</param>
    /// <param name="folder">The folder.</param>
    /// <returns>The report.</returns>
    /// <exception cref="InvalidOperationException">The tool wrote no report.</exception>
    public static OpenCheckReport Run(string tool, string repositoryRoot, string folder)
    {
        ProcessStartInfo start = new("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in (string[])[tool, "open-check", "--root", repositoryRoot, "--folder", folder])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start.");
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        string report = Path.Combine(folder, OpenCheckReport.FileName);
        return File.Exists(report)
            ? OpenCheckReport.Parse(File.ReadAllText(report))
            : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"powersharp-reference-render ended with {process.ExitCode} and no report. {output}{error.GetAwaiter().GetResult()}"));
    }

    /// <summary>Turns the answer of the tool into results: a repair, a hang and another number of slides fail the file, and a file that was not checked is skipped.</summary>
    /// <param name="report">The report of the tool.</param>
    /// <returns>The results, one for each file of the list.</returns>
    public static RoundTripReport Judge(OpenCheckReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new RoundTripReport($"{report.Results.Count} outputs in PowerPoint {report.Version} ({report.Build}) on {report.Platform}", "pptx", [.. report.Results.Select(result => Judge(result, report.Stopped))]);
    }

    private static RoundTripFileResult Judge(OpenCheckResult result, string? stopped)
    {
        string id = result.Item.IsControl ? ControlName : result.Item.Corpus;
        RoundTripFinding[] failures = result.Problem is { } problem ? [new RoundTripFinding("PSH-RT-011", PackageComparer.PackagePlace, null, result.Outcome.ToString(), "opens without a repair", problem, null)] : [];
        RoundTripOutcome outcome = failures.Length > 0 ? RoundTripOutcome.Failed : result.WasChecked ? RoundTripOutcome.Passed : RoundTripOutcome.Skipped;
        string? reason = outcome == RoundTripOutcome.Skipped ? result.Message ?? stopped ?? "not checked" : null;
        return new RoundTripFileResult(id, outcome, failures, [], new Dictionary<string, int>(), IsTruncated: false, reason);
    }

    // The first slide is no longer well-formed.
    private static byte[] Damage(byte[] package)
    {
        using MemoryStream stream = new();
        stream.Write(package);
        using (ZipArchive zip = new(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry slide = zip.Entries.First(static entry => entry.FullName.StartsWith("ppt/slides/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal));
            string name = slide.FullName;
            slide.Delete();
            using Stream content = zip.CreateEntry(name).Open();
            content.Write(Encoding.UTF8.GetBytes("<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld>"));
        }

        return stream.ToArray();
    }
}
