// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using PowerSharp.CorpusGen;

namespace PowerSharp.Soak;

/// <summary>
/// <c>powersharp-soak [--duration &lt;24h|30m|90s&gt;] [--decks &lt;dir&gt;] [--workers &lt;n&gt;] [--out &lt;dir&gt;]</c>. Exit codes: 0 the run passed, 1 it did not, 2 usage error.
/// Without <c>--decks</c> the decks are those of the size classes XS, S and M (spec 35 section 3.3), which are generated first.
/// </summary>
internal static class SoakCli
{
    private const string Usage = "usage: powersharp-soak [--duration <24h|30m|90s>] [--decks <dir>] [--workers <n>] [--out <dir>]";

    private static readonly string[] s_extensions = [".pptx", ".pptm", ".ppsx", ".potx", ".ppt", ".odp"];

    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var duration = TimeSpan.FromHours(24);
        string? decks = null;
        string folder = Path.Combine("artifacts", "soak");
        int? workers = null;
        for (int i = 0; i < args.Count; i += 2)
        {
            string? value = i + 1 < args.Count ? args[i + 1] : null;
            switch (args[i])
            {
                case "--duration" when TryParseDuration(value, out TimeSpan parsed):
                    duration = parsed;
                    break;
                case "--decks" when value is not null && Directory.Exists(value):
                    decks = value;
                    break;
                case "--workers" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count is >= 1 and <= 256:
                    workers = count;
                    break;
                case "--out" when value is not null:
                    folder = value;
                    break;
                default:
                    error.WriteLine(Usage);
                    return 2;
            }
        }

        _ = Directory.CreateDirectory(folder);
        string[] files = decks is null
            ? Generate(Path.Combine(folder, "decks"))
            : [.. Directory.EnumerateFiles(decks, "*", SearchOption.AllDirectories).Where(static file => s_extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)];
        if (files.Length == 0)
        {
            error.WriteLine("The folder has no presentation.");
            return 2;
        }

        var settings = SoakSettings.For(duration);
        settings = settings with { Workers = workers ?? settings.Workers };
        output.WriteLine(FormattableString.Invariant($"soak: {files.Length} decks, {settings.Workers} workers, {duration}, warm-up {settings.WarmUp}, a sample each {settings.Interval}"));
        LoadAssemblies();
        SoakResult result = Soak.Run(files, Soak.Process, settings, sample => output.WriteLine(Line(sample)));
        Write(folder, settings, result);
        foreach (string failure in result.Failures)
        {
            error.WriteLine(failure);
        }

        foreach (string problem in result.Verdict.Problems)
        {
            error.WriteLine(problem);
        }

        output.Write(Summary(result));
        return result.Passed ? 0 : 1;
    }

    // Everything the program can use, before the clock starts: an assembly holds a descriptor from the moment it is loaded, and some are loaded only when code is compiled again, much later.
    private static void LoadAssemblies()
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        var waiting = new Queue<Assembly>([Assembly.GetExecutingAssembly()]);
        while (waiting.TryDequeue(out Assembly? assembly))
        {
            foreach (AssemblyName name in assembly.GetReferencedAssemblies().Where(name => known.Add(name.FullName)))
            {
                waiting.Enqueue(Assembly.Load(name));
            }
        }
    }

    /// <summary>Reads a duration: a whole number and <c>h</c>, <c>m</c> or <c>s</c>.</summary>
    public static bool TryParseDuration(string? text, out TimeSpan duration)
    {
        duration = default;
        if (text is not { Length: > 1 } || !int.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count is < 1 or > 1_000_000)
        {
            return false;
        }

        duration = text[^1] switch
        {
            'h' => TimeSpan.FromHours(count),
            'm' => TimeSpan.FromMinutes(count),
            's' => TimeSpan.FromSeconds(count),
            _ => default,
        };
        return duration > TimeSpan.Zero;
    }

    /// <summary>Gets the result as Markdown.</summary>
    public static string Summary(SoakResult result)
    {
        const double Megabyte = 1024 * 1024;
        SoakVerdict verdict = result.Verdict;
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"### Soak: {(result.Passed ? "passed" : "FAILED")}\n\n");
        _ = text.Append(CultureInfo.InvariantCulture, $"{(result.Samples.Count == 0 ? 0 : result.Samples[^1].Rounds)} decks, {result.Failures.Count} failures, {result.Samples.Count} samples\n\n");
        _ = text.Append("| After the warm-up | Start | End |\n|---|---:|---:|\n");
        _ = text.Append(CultureInfo.InvariantCulture, $"| Working set (MB) | {verdict.WorkingSet.Start / Megabyte:F1} | {verdict.WorkingSet.End / Megabyte:F1} |\n");
        _ = text.Append(CultureInfo.InvariantCulture, $"| Managed heap (MB) | {verdict.ManagedHeap.Start / Megabyte:F1} | {verdict.ManagedHeap.End / Megabyte:F1} |\n");
        _ = text.Append(CultureInfo.InvariantCulture, $"| Handles | {verdict.Handles.Start:F1} | {verdict.Handles.End:F1} |\n");
        _ = text.Append(CultureInfo.InvariantCulture, $"| Threads | {verdict.Threads.Start:F1} | {verdict.Threads.End:F1} |\n");
        foreach (string problem in verdict.Problems)
        {
            _ = text.Append("\n- ").Append(problem);
        }

        return text.Append('\n').ToString();
    }

    private static string Line(SoakSample sample)
    {
        const long Megabyte = 1024 * 1024;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{sample.Elapsed:hh\\:mm\\:ss} working set {sample.WorkingSet / Megabyte} MB, heap {sample.ManagedHeap / Megabyte} MB, {sample.Handles} handles, {sample.Threads} threads, {sample.Rounds} decks");
    }

    private static string[] Generate(string folder)
    {
        _ = Directory.CreateDirectory(folder);
        List<string> files = [];
        foreach (SizeClass size in (SizeClass[])[SizeClass.XS, SizeClass.S, SizeClass.M])
        {
            foreach ((DocumentFormat format, string extension) in ((DocumentFormat, string)[])[(DocumentFormat.Pptx, ".pptx"), (DocumentFormat.Ppt, ".ppt"), (DocumentFormat.Odp, ".odp")])
            {
                string file = Path.Combine(folder, size + extension);
                File.WriteAllBytes(file, CorpusGenerator.Generate(size, format));
                files.Add(file);
            }
        }

        return [.. files];
    }

    private static void Write(string folder, SoakSettings settings, SoakResult result)
    {
        using (FileStream file = File.Create(Path.Combine(folder, "soak.json")))
        using (var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("passed", result.Passed);
            writer.WriteNumber("seconds", settings.Duration.TotalSeconds);
            writer.WriteNumber("warmUpSeconds", settings.WarmUp.TotalSeconds);
            writer.WriteNumber("workers", settings.Workers);
            writer.WriteStartArray("problems");
            foreach (string problem in result.Verdict.Problems.Concat(result.Failures))
            {
                writer.WriteStringValue(problem);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("samples");
            foreach (SoakSample sample in result.Samples)
            {
                writer.WriteStartObject();
                writer.WriteNumber("seconds", Math.Round(sample.Elapsed.TotalSeconds, 1));
                writer.WriteNumber("workingSet", sample.WorkingSet);
                writer.WriteNumber("managedHeap", sample.ManagedHeap);
                writer.WriteNumber("handles", sample.Handles);
                writer.WriteNumber("threads", sample.Threads);
                writer.WriteNumber("rounds", sample.Rounds);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        File.WriteAllText(Path.Combine(folder, "soak.md"), Summary(result), new UTF8Encoding(false));
    }
}
