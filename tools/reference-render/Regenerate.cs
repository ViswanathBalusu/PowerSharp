// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>A page whose picture of PowerPoint changed with the build.</summary>
/// <param name="Page">The page, as <see cref="VisualPage.Parse"/> reads it.</param>
/// <param name="OldBuild">The version and build of the old picture.</param>
/// <param name="Metrics">How far the pictures are apart, or <see langword="null"/> when <paramref name="Message"/> says why they were not compared.</param>
/// <param name="Message">Why they were not compared, or <see langword="null"/>.</param>
/// <param name="SideBySide">The picture with the old page, the new page and the heatmap, relative to the report, or <see langword="null"/>.</param>
internal sealed record TruthChange(string Page, string OldBuild, ImageComparison? Metrics, string? Message, string? SideBySide);

/// <summary>
/// What a new build of PowerPoint changed (FR-TST-173): <c>truth-changes.json</c> and <c>truth-changes.md</c>. The report holds no result of PowerSharp, and the results of the
/// visual harness hold none of these.
/// </summary>
/// <param name="Platform">The platform of PowerPoint.</param>
/// <param name="NewBuild">The version and build of the new pictures.</param>
/// <param name="Unchanged">How many pages have the same pixels.</param>
/// <param name="Added">How many pages had no picture before.</param>
/// <param name="Changed">The other pages, the largest change first.</param>
/// <param name="Kept">The files that PowerPoint did not render again, with the reason; they keep their old pictures.</param>
internal sealed record TruthChangeReport(string Platform, string NewBuild, int Unchanged, int Added, IReadOnlyList<TruthChange> Changed, IReadOnlyList<string> Kept)
{
    /// <summary>The name of the report for tools.</summary>
    public const string FileName = "truth-changes.json";

    /// <summary>The name of the report for people.</summary>
    public const string MarkdownFileName = "truth-changes.md";

    /// <summary>Gives the report for people.</summary>
    /// <returns>The text, with LF line ends.</returns>
    public string ToMarkdown()
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        StringBuilder text = new();
        _ = text.Append(invariant, $"# Truth baselines after a change of PowerPoint\n\nPowerPoint {NewBuild} on {Platform}. These are differences between two builds of PowerPoint, not results of PowerSharp (FR-TST-173).\n\n");
        _ = text.Append(invariant, $"{Unchanged} pages have the same pixels, {Changed.Count} changed, {Added} are new, {Kept.Count} files keep their old pictures.\n");
        if (Changed.Count > 0)
        {
            _ = text.Append("\n| Page | Old build | SSIM | Pixels above 2/255 | Pictures |\n|---|---|---|---|---|\n");
            foreach (TruthChange change in Changed)
            {
                string metrics = change.Metrics is { } values ? string.Create(invariant, $"{values.Ssim:F4} | {values.Pixels.ShareAbove2:P2}") : change.Message + " |";
                _ = text.Append(invariant, $"| {change.Page} | {change.OldBuild} | {metrics} | {(change.SideBySide is { } path ? $"[old, new, difference]({path})" : string.Empty)} |\n");
            }
        }

        foreach (string kept in Kept)
        {
            _ = text.Append(kept == Kept[0] ? "\nNot rendered again:\n\n" : string.Empty).Append(invariant, $"- {kept}\n");
        }

        return text.ToString();
    }
}

/// <summary>Compares truth baselines of two builds of PowerPoint (T36.15.03, FR-TST-173).</summary>
internal static class Regenerate
{
    /// <summary>Gets the corpus files that have a truth baseline of a platform.</summary>
    /// <param name="baselines">The baselines.</param>
    /// <param name="platform">The platform.</param>
    /// <returns>The IDs, sorted.</returns>
    public static IReadOnlyList<string> Files(BaselineStore baselines, string platform)
    {
        return [.. Entries(baselines, platform).Select(static entry => entry.Corpus).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Tells whether a truth baseline of the platform was made by another build.</summary>
    /// <param name="baselines">The baselines.</param>
    /// <param name="platform">The platform.</param>
    /// <param name="info">The PowerPoint of this computer.</param>
    /// <returns><see langword="true"/> when the baselines have to be made again.</returns>
    public static bool IsNeeded(BaselineStore baselines, string platform, PowerPointInfo info)
    {
        return Entries(baselines, platform).Any(entry => Build(entry) != Build(info));
    }

    /// <summary>Compares the old pictures with the new ones and writes both reports.</summary>
    /// <param name="baselines">The store of the pictures. The old ones are still in it, because it never deletes.</param>
    /// <param name="recorded">The baselines of the run.</param>
    /// <param name="run">The report of the run.</param>
    /// <param name="output">The folder of the reports.</param>
    /// <returns>The report.</returns>
    public static TruthChangeReport Compare(BaselineStore baselines, IReadOnlyList<RecordedBaseline> recorded, ReferenceReport run, string output)
    {
        List<TruthChange> changed = [];
        foreach ((BaselineEntry? old, BaselineEntry entry) in recorded)
        {
            if (old is not null && old.Sha256 != entry.Sha256)
            {
                changed.Add(Compare(baselines, old, entry, output));
            }
        }

        TruthChangeReport report = new(
            run.Platform,
            $"{run.Version} ({run.Build})",
            recorded.Count(static pair => pair.Old?.Sha256 == pair.New.Sha256),
            recorded.Count(static pair => pair.Old is null),
            [.. changed.OrderBy(static change => change.Metrics?.Ssim ?? -1).ThenBy(static change => change.Page, StringComparer.Ordinal)],
            [.. run.Files.Where(static file => file.Pages.Count == 0).Select(file => $"{file.Corpus}: {file.Message ?? run.Stopped ?? "not run"}")]);
        _ = Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, TruthChangeReport.FileName), JsonSerializer.Serialize(report, ReferenceJson.Default.TruthChangeReport) + "\n");
        File.WriteAllText(Path.Combine(output, TruthChangeReport.MarkdownFileName), report.ToMarkdown());
        return report;
    }

    private static TruthChange Compare(BaselineStore baselines, BaselineEntry old, BaselineEntry entry, string output)
    {
        string page = entry.Page.ToString();
        if (baselines.ReadImage(old) is not { } oldPng)
        {
            return new TruthChange(page, Build(old), null, "the old picture is neither in the cache nor in the store", null);
        }

        RgbaImage before = TestPng.Read(oldPng);
        RgbaImage after = TestPng.Read(baselines.ReadImage(entry)!);
        if (before.Width != after.Width || before.Height != after.Height)
        {
            return new TruthChange(page, Build(old), null, string.Create(CultureInfo.InvariantCulture, $"the size changed from {before.Width} x {before.Height} to {after.Width} x {after.Height}"), null);
        }

        ImageMask? mask = entry.Mask();
        ImageComparison metrics = ImageComparer.Compare(before, after, mask);
        string name = "truth-changes/" + page.Replace('/', '_').Replace('#', '_') + ".png";
        _ = Directory.CreateDirectory(Path.Combine(output, "truth-changes"));
        File.WriteAllBytes(Path.Combine(output, name), TestPng.Write(SideBySide.Compose(before, after, Heatmap.Draw(before, after, mask))));
        return new TruthChange(page, Build(old), metrics, null, name);
    }

    private static string Build(BaselineEntry entry)
    {
        return $"{entry.RendererVersion} ({entry.RendererBuild})";
    }

    private static string Build(PowerPointInfo info)
    {
        return $"{info.Version} ({info.Build})";
    }

    private static IEnumerable<BaselineEntry> Entries(BaselineStore baselines, string platform)
    {
        return baselines.Manifests.Values.SelectMany(static manifest => manifest.Entries).Where(entry => entry.Platform == platform);
    }
}
