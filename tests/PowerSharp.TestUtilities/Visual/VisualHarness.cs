// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Testing.Visual;

/// <summary>What a run of the visual harness is made with.</summary>
public sealed record VisualHarnessOptions
{
    /// <summary>Gets the thresholds.</summary>
    public Thresholds Thresholds { get; init; } = Thresholds.Milestone2;

    /// <summary>Gets the settings of pages without a baseline; other pages use the settings of their baseline.</summary>
    public VisualSettings Settings { get; init; } = VisualSettings.Default;

    /// <summary>Gets the platform whose pictures of PowerPoint are the truth. The pictures of another platform are never mixed into the same median.</summary>
    public string TruthPlatform { get; init; } = ReferenceProvenance.Windows;

    /// <summary>Gets the folder of the results and of the pictures of failing pages, or <see langword="null"/> to write nothing.</summary>
    public string? OutputDirectory { get; init; }

    /// <summary>Gets the version of PowerSharp that the results name.</summary>
    public string RendererVersion { get; init; } = "0.0.0";

    /// <summary>Gets the build that the results name, for example the commit.</summary>
    public string RendererBuild { get; init; } = "local";
}

/// <summary>
/// Renders pages, compares them with their truth and regression baselines and applies the thresholds of FR-TST-144 (T36.04.05): the regression thresholds to every page,
/// the truth thresholds to the median and the fifth percentile of the subset.
/// </summary>
public sealed class VisualHarness
{
    private readonly BaselineStore _baselines;
    private readonly IReadOnlyList<IPageRenderer> _renderers;
    private readonly VisualHarnessOptions _options;

    /// <summary>Initializes a harness.</summary>
    /// <param name="baselines">The baselines.</param>
    /// <param name="renderers">The renderers; the first one that can render a page does.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    public VisualHarness(BaselineStore baselines, IEnumerable<IPageRenderer> renderers, VisualHarnessOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(baselines);
        ArgumentNullException.ThrowIfNull(renderers);
        _baselines = baselines;
        _renderers = [.. renderers];
        _options = options ?? new VisualHarnessOptions();
    }

    /// <summary>Runs the harness.</summary>
    /// <param name="pages">The pages of the subset.</param>
    /// <returns>The results, which are also written to the output folder.</returns>
    public VisualResults Run(IEnumerable<VisualPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        Thresholds thresholds = _options.Thresholds;
        VisualPage[] all = [.. pages];
        PageResult[] results = [.. all.Select(RunPage)];
        double[] truth = [.. results.SelectMany(static page => page.Baselines).Where(static result => result.Kind == Name(BaselineKind.Truth) && result.Metrics is not null).Select(static result => result.Metrics!.Ssim)];
        List<string> failures = [];
        double? median = truth.Length == 0 ? null : Thresholds.Median(truth);
        double? fifth = truth.Length == 0 ? null : Thresholds.FifthPercentile(truth);
        if (median < thresholds.TruthMedian)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"The median SSIM against PowerPoint is {median:F4}, below {thresholds.TruthMedian}."));
        }

        if (fifth < thresholds.TruthFifthPercentile)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"The fifth percentile of the SSIM against PowerPoint is {fifth:F4}, below {thresholds.TruthFifthPercentile}."));
        }

        VisualResults run = new()
        {
            RendererVersion = _options.RendererVersion,
            RendererBuild = _options.RendererBuild,
            Pages = results,
            TruthMedian = median,
            TruthFifthPercentile = fifth,
            SubsetFailures = failures,
            TruthSkipped = TruthAvailability.Create(_baselines, all, _options.TruthPlatform).Note,
        };
        if (_options.OutputDirectory is { } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, VisualResults.FileName), run.ToJson());
        }

        return run;
    }

    /// <summary>Turns results into a SARIF run with the rules of <see cref="HarnessRules.Visual"/>.</summary>
    /// <param name="results">The results.</param>
    /// <returns>The builder, to which the caller can add the invocation.</returns>
    public SarifRunBuilder ToSarif(VisualResults results)
    {
        ArgumentNullException.ThrowIfNull(results);
        SarifRunBuilder builder = HarnessRules.Create(HarnessRules.VisualHarness, results.RendererVersion);
        foreach (PageResult result in results.Pages)
        {
            var page = VisualPage.Parse(result.Page);

            // corpus://<group>/<name>/<kind>-<number>: the URI takes the two segments of the corpus ID one by one.
            string part = string.Create(CultureInfo.InvariantCulture, $"{page.Corpus[(page.Group.Length + 1)..]}/{page.PageKind}-{page.PageIndex}");
            if (result.DisplayListChange is { } change)
            {
                // The thresholds decide whether the page fails; a changed scene in a page that passes is a warning.
                Dictionary<string, double> lines = new() { ["addedLines"] = change.Added, ["removedLines"] = change.Removed };
                string text = string.Create(CultureInfo.InvariantCulture, $"The display list changed: {change.Added} lines added, {change.Removed} removed.");
                _ = builder.AddFinding(new HarnessFinding("PSH-VI-005", text, page.Group, part, Level: result.Failed ? null : SarifLevel.Warning, Metrics: lines));
            }

            if (result.Message is { } message)
            {
                _ = builder.AddFinding(new HarnessFinding(result.Failed ? "PSH-VI-001" : "PSH-VI-004", message, page.Group, part));
            }

            foreach (BaselineResult baseline in result.Baselines.Where(static baseline => baseline.Failed || baseline.Metrics is null))
            {
                Dictionary<string, double> metrics = baseline.Metrics is { } values
                    ? new() { ["ssim"] = values.Ssim, ["shareAbove2"] = values.Pixels.ShareAbove2, ["shareAbove16"] = values.Pixels.ShareAbove16, ["maxDifference"] = values.Pixels.MaxChannelDifference }
                    : [];
                string rule = !baseline.Failed ? "PSH-VI-004" : baseline.Metrics?.Ssim >= _options.Thresholds.RegressionSsim ? "PSH-VI-002" : "PSH-VI-001";
                _ = builder.AddFinding(new HarnessFinding(rule, $"{baseline.Kind}: {baseline.Message}", page.Group, part, Metrics: metrics));
            }
        }

        return builder;
    }

    internal static string Name(BaselineKind kind)
    {
        return kind == BaselineKind.Truth ? "truth" : "regression";
    }

    private PageResult RunPage(VisualPage page)
    {
        (BaselineEntry? truth, BaselineEntry? regression) = _baselines.Find(page, _options.TruthPlatform);
        VisualSettings settings = (truth ?? regression)?.Settings ?? _options.Settings;
        string? listPath = null;
        DisplayListChange? change = null;
        PageResult Without(string message, bool failed)
        {
            return new PageResult { Page = page.ToString(), Settings = settings, Failed = failed, Baselines = [], DisplayList = listPath, DisplayListChange = change, Message = message };
        }

        if (_renderers.FirstOrDefault(renderer => renderer.CanRender(page)) is not { } renderer)
        {
            return Without("No renderer draws this page.", failed: true);
        }

        Dictionary<VisualSettings, RgbaImage> images = [];
        RgbaImage Render(VisualSettings with)
        {
            return images.TryGetValue(with, out RgbaImage? image) ? image : images[with] = renderer.Render(page, with);
        }

        try
        {
            // The scene comes before the pixels (FR-TST-149), so its changes are known even when the page cannot be drawn.
            if (renderer.GetDisplayList(page, regression?.Settings ?? settings) is { } list)
            {
                listPath = Save(page, DisplayListDiff.ListFileName, list);
                if (regression is not null && _baselines.ReadDisplayList(regression) is { } approved && DisplayListDiff.Create(approved, list) is { IsChanged: true } diff)
                {
                    change = new DisplayListChange(diff.Added, diff.Removed, Save(page, DisplayListDiff.DiffFileName, diff.Text));
                }
            }

            RgbaImage actual = Render(settings);
            List<BaselineResult> results = [];
            DifferenceSignature? difference = null;
            foreach (BaselineEntry entry in new[] { truth, regression }.OfType<BaselineEntry>())
            {
                (BaselineResult result, DifferenceSignature? signature) = Compare(page, entry, Render(entry.Settings), renderer);
                results.Add(result);

                // What fails the page says more about its cause than its distance from PowerPoint.
                difference = result.Failed ? signature ?? difference : difference ?? signature;
            }

            bool failed = results.Exists(static result => result.Failed);
            return new PageResult
            {
                Page = page.ToString(),
                Settings = settings,
                Failed = failed,
                Inconclusive = !failed && !results.Exists(static result => result.Metrics is not null),
                DisplayList = listPath,
                DisplayListChange = change,
                Difference = difference,
                Baselines = results,
                // A page that has no approved image yet also needs its picture, for the triage to approve it. So does a page that is far from PowerPoint.
                Actual = failed || regression is null || results.Exists(static result => result.SideBySide is not null) ? Save(page, "actual", Render(regression?.Settings ?? settings)) : null,
                Message = truth is null && regression is null ? "no reference: the page has no baseline." : null,
            };
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or InvalidDataException))
        {
            return Without($"Rendering failed: {exception.GetType().Name}: {exception.Message}", failed: true);
        }
    }

    private (BaselineResult Result, DifferenceSignature? Difference) Compare(VisualPage page, BaselineEntry entry, RgbaImage actual, IPageRenderer renderer)
    {
        string kind = Name(entry.Kind);
        bool regression = entry.Kind == BaselineKind.Regression;
        if (_baselines.ReadImage(entry) is not { } png)
        {
            return (new BaselineResult { Kind = kind, Failed = false, Message = $"no reference: the image {entry.Sha256} is neither in the cache nor in the store." }, null);
        }

        if (!regression && renderer.GetMissingFonts(page, entry.Settings) is { Count: > 0 } fonts)
        {
            return (new BaselineResult { Kind = kind, Failed = false, Message = $"not comparable: the reference has fonts that are not here: {string.Join(", ", fonts)}." }, null);
        }

        RgbaImage expected = TestPng.Read(png);
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            return (
                new BaselineResult
                {
                    Kind = kind,
                    Failed = true,
                    Message = $"The baseline has {expected.Width} x {expected.Height} pixels, the page {actual.Width} x {actual.Height}.",
                    SideBySide = Save(page, kind + "-side-by-side", SideBySide.Compose(expected, actual)),
                },
                null);
        }

        ImageMask? mask = entry.Mask();
        ImageComparison metrics = ImageComparer.Compare(expected, actual, mask);
        if (page.PageKind == "shape")
        {
            // RR-TST-005: an alpha error of white content is invisible over white.
            metrics = metrics with { Ssim = Math.Min(metrics.Ssim, Ssim.Compute(expected, actual, 0, mask)) };
        }

        // A page that is far from PowerPoint does not fail by itself (FR-TST-144 looks at the subset), but its pictures are what a person needs to see why the subset fails.
        Thresholds thresholds = _options.Thresholds;
        bool failed = regression && (metrics.Ssim < thresholds.RegressionSsim || metrics.Pixels.ShareAbove2 > thresholds.RegressionShareAbove2);
        bool show = failed || (!regression && metrics.Ssim < thresholds.TruthMedian);
        RgbaImage? heatmap = show ? Heatmap.Draw(expected, actual, mask) : null;
        BaselineResult result = new()
        {
            Kind = kind,
            Failed = failed,
            Metrics = metrics,
            Message = show ? metrics.ToString() : null,
            Heatmap = heatmap is null ? null : Save(page, kind + "-heatmap", heatmap),
            SideBySide = heatmap is null ? null : Save(page, kind + "-side-by-side", SideBySide.Compose(expected, actual, heatmap)),
        };
        return (result, show ? DifferenceSignature.Create(expected, actual, renderer.GetElements(page, entry.Settings), mask) : null);
    }

    // Returns the path relative to the results file, with slashes.
    private string? Save(VisualPage page, string name, RgbaImage image)
    {
        return Save(page, name + ".png", path => File.WriteAllBytes(path, TestPng.Write(image)));
    }

    private string? Save(VisualPage page, string fileName, string text)
    {
        return Save(page, fileName, path => File.WriteAllText(path, text));
    }

    private string? Save(VisualPage page, string fileName, Action<string> write)
    {
        if (_options.OutputDirectory is not { } root)
        {
            return null;
        }

        string folder = page.ToString().Replace('/', '_').Replace('#', '_');
        Directory.CreateDirectory(Path.Combine(root, folder));
        write(Path.Combine(root, folder, fileName));
        return $"{folder}/{fileName}";
    }
}
