// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing.Visual;

namespace PowerSharp.VisualTool;

/// <summary>Lists what a run of the visual harness found (FR-TST-147), one item for each probable cause (FR-TST-151).</summary>
internal static class Triage
{
    /// <summary>Lists the pages.</summary>
    /// <param name="results">The results.</param>
    /// <param name="folder">The folder of the results, for the paths of the pictures.</param>
    /// <param name="output">Where the list goes.</param>
    /// <returns>The exit code: 1 when something fails.</returns>
    public static int Run(VisualResults results, string folder, TextWriter output)
    {
        // The worst pages first; pages that have no metrics (other size, no image) before them.
        PageResult[] failing = [.. results.Pages.Where(static page => page.Failed).OrderBy(static page => page.Baselines.Min(static baseline => baseline.Metrics?.Ssim) ?? -1).ThenBy(static page => page.Page, StringComparer.Ordinal)];
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{failing.Length} of {results.Pages.Count} pages fail (PowerSharp {results.RendererVersion}, {results.RendererBuild})."));
        IReadOnlyList<Cluster> clusters = Cluster.Create(failing);
        if (clusters.Count < failing.Length)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"They have {clusters.Count} probable causes."));
        }

        foreach (Cluster cluster in clusters)
        {
            Write(cluster.Pages[0], folder, output, static baseline => baseline.Failed);
            if (cluster.Pages.Count > 1)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {cluster.Pages.Count - 1} more with {cluster.Cause}"));
                foreach (PageResult page in cluster.Pages.Skip(1))
                {
                    string? picture = page.Baselines.FirstOrDefault(static baseline => baseline is { Failed: true, SideBySide: not null })?.SideBySide;
                    output.WriteLine($"    {page.Page}{(picture is null ? string.Empty : "  " + Full(folder, picture))}");
                }
            }
        }

        if (results.TruthSkipped is { } note)
        {
            output.WriteLine(note);
        }

        foreach (string failure in results.SubsetFailures)
        {
            output.WriteLine();
            output.WriteLine("Subset: " + failure);
        }

        if (results.SubsetFailures.Count > 0)
        {
            output.WriteLine("The pages furthest from PowerPoint:");
            foreach (PageResult page in results.Pages.Where(static page => Truth(page)?.SideBySide is not null).OrderBy(static page => Truth(page)!.Metrics?.Ssim ?? -1).Take(20))
            {
                Write(page, folder, output, static baseline => baseline.Kind == "truth");
            }
        }

        // A changed scene in a page that passes: the pixels are within the tolerance, or the change does not show.
        PageResult[] changed = [.. results.Pages.Where(static page => page is { Failed: false, DisplayListChange: not null })];
        if (changed.Length > 0)
        {
            output.WriteLine();
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{changed.Length} pages pass with another display list:"));
            foreach (PageResult page in changed)
            {
                output.WriteLine($"  {page.Page}  {(page.DisplayListChange!.Diff is { } diff ? Full(folder, diff) : string.Empty)}");
            }
        }

        PageResult[] inconclusive = [.. results.Pages.Where(static page => page.Inconclusive)];
        if (inconclusive.Length > 0)
        {
            output.WriteLine();
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{inconclusive.Length} pages were not compared:"));
            foreach (PageResult page in inconclusive)
            {
                output.WriteLine($"  {page.Page}  {page.Message ?? string.Join(" ", page.Baselines.Select(static baseline => baseline.Message))}");
            }
        }

        PageResult[] pending = [.. results.Pages.Where(static page => page is { Failed: false, Actual: not null } && !page.Baselines.Any(static baseline => baseline.Kind == "regression"))];
        if (pending.Length > 0)
        {
            output.WriteLine();
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{pending.Length} pages have no approved image yet:"));
            foreach (PageResult page in pending)
            {
                output.WriteLine($"  {page.Page}  {Full(folder, page.Actual!)}");
            }
        }

        return results.Failed ? Cli.Failed : Cli.Success;
    }

    private static BaselineResult? Truth(PageResult page)
    {
        return page.Baselines.FirstOrDefault(static baseline => baseline.Kind == "truth");
    }

    private static void Write(PageResult page, string folder, TextWriter output, Func<BaselineResult, bool> which)
    {
        output.WriteLine();
        output.WriteLine(page.Page);
        if (page.Message is { } message)
        {
            output.WriteLine("  " + message);
        }

        if (page.DisplayListChange is { } change)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  display list: {change.Added} lines added, {change.Removed} removed{(change.Diff is { } diff ? ": " + Full(folder, diff) : string.Empty)}"));
        }

        if (page.Difference is { Elements.Count: > 0 } difference)
        {
            output.WriteLine("  elements under the differences: " + string.Join(", ", difference.Elements));
        }

        foreach (BaselineResult baseline in page.Baselines.Where(which))
        {
            output.WriteLine($"  {baseline.Kind}: {baseline.Message}");
            if (baseline.SideBySide is { } picture)
            {
                output.WriteLine("  baseline | actual | heatmap: " + Full(folder, picture));
            }
        }
    }

    private static string Full(string folder, string relative)
    {
        return Path.GetFullPath(relative, folder);
    }
}
