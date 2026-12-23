// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Visual;

/// <summary>The comparison of a page with one baseline.</summary>
public sealed record BaselineResult
{
    /// <summary>Gets the kind of the baseline.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets a value that tells whether this comparison makes the page fail.</summary>
    public required bool Failed { get; init; }

    /// <summary>Gets the metrics, or <see langword="null"/> when the images could not be compared.</summary>
    public ImageComparison? Metrics { get; init; }

    /// <summary>Gets why the comparison failed or was not made, or <see langword="null"/>.</summary>
    public string? Message { get; init; }

    /// <summary>Gets the path of the side-by-side picture (baseline, actual, heatmap) relative to the results file, or <see langword="null"/>.</summary>
    public string? SideBySide { get; init; }

    /// <summary>Gets the path of the heatmap relative to the results file, or <see langword="null"/>.</summary>
    public string? Heatmap { get; init; }
}

/// <summary>The result of one page.</summary>
public sealed record PageResult
{
    /// <summary>Gets the page, as <see cref="VisualPage.Parse"/> reads it.</summary>
    public required string Page { get; init; }

    /// <summary>Gets the settings that the page was rendered with.</summary>
    public required VisualSettings Settings { get; init; }

    /// <summary>Gets a value that tells whether the page fails.</summary>
    public required bool Failed { get; init; }

    /// <summary>Gets the comparisons: with the truth baseline and with the regression baseline, as far as they exist.</summary>
    public required IReadOnlyList<BaselineResult> Baselines { get; init; }

    /// <summary>Gets the path of the rendered image relative to the results file, or <see langword="null"/> when the page passed.</summary>
    public string? Actual { get; init; }

    /// <summary>Gets why the page has no comparison, or <see langword="null"/>.</summary>
    public string? Message { get; init; }
}

/// <summary>The results of a run of the visual harness, which <c>tools/visual</c> reads (T36.04.05, T36.04.06).</summary>
public sealed record VisualResults
{
    /// <summary>The name of the results file in the output folder.</summary>
    public const string FileName = "visual-results.json";

    /// <summary>Gets the version of PowerSharp that rendered the pages.</summary>
    public required string RendererVersion { get; init; }

    /// <summary>Gets the build that rendered the pages, for example a commit.</summary>
    public required string RendererBuild { get; init; }

    /// <summary>Gets the pages in the order of the run.</summary>
    public required IReadOnlyList<PageResult> Pages { get; init; }

    /// <summary>Gets the median SSIM against truth baselines, or <see langword="null"/> without any.</summary>
    public double? TruthMedian { get; init; }

    /// <summary>Gets the fifth percentile of the SSIM against truth baselines, or <see langword="null"/> without any.</summary>
    public double? TruthFifthPercentile { get; init; }

    /// <summary>Gets what the subset as a whole misses.</summary>
    public required IReadOnlyList<string> SubsetFailures { get; init; }

    /// <summary>Gets a value that tells whether every page and the subset pass.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Passed => SubsetFailures.Count == 0 && Pages.All(static page => !page.Failed);

    /// <summary>Reads a results file.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The results.</returns>
    /// <exception cref="JsonException">The text has another form.</exception>
    public static VisualResults Parse(string json)
    {
        return JsonSerializer.Deserialize(json, BaselineJson.Default.VisualResults) ?? throw new JsonException("The results are null.");
    }

    /// <summary>Writes the results file.</summary>
    /// <returns>The text, with LF line ends.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, BaselineJson.Default.VisualResults) + "\n";
    }
}
