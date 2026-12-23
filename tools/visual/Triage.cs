// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing.Visual;

namespace PowerSharp.VisualTool;

/// <summary>Lists what a run of the visual harness found (FR-TST-147).</summary>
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
        foreach (PageResult page in failing)
        {
            Write(page, folder, output, static baseline => baseline.Failed);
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

        return results.Passed ? Cli.Success : Cli.Failed;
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
