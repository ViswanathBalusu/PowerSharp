// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Visual;

/// <summary>Titles, legends and manual layouts against PowerPoint's pictures (T17.27.04); <see cref="ChartLayoutBoxTests"/> compares the boxes of the same charts.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-CHR-021")]
public sealed class TitleLegendVisualTests
{
    private const string Deck = "charts-title-legend";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Deck_CoversTheRules()
    {
        string[] variants = [.. ChartCorpus.Slides.Where(static slide => slide.Deck == Deck).Select(static slide => slide.Variant)];

        string[] positions = ["Right", "Left", "Top", "Bottom", "TopRight"];
        string[] expected = ["title-automatic", "title-automatic-several", "title-deleted", "title-text", "title-overlay", "title-moved", "title-shifted", "legend-moved",
            "plot-Inner-factor", "plot-Inner-edge", "plot-Outer-factor", "plot-Outer-edge", .. positions.Select(static name => "legend-" + name), .. positions.Select(static name => $"legend-{name}-overlay")];
        Assert.IsEmpty(expected.Except(variants, StringComparer.Ordinal));
    }

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void EveryChart_LooksAsInPowerPoint()
    {
        (ChartCorpusSlide Slide, double Ssim)[] scores = ChartCorpus.Compare(ChartCorpus.Slides.Where(static slide => slide.Deck == Deck));

        string text = string.Join('\n', scores.Select(static score => string.Create(CultureInfo.InvariantCulture, $"{score.Slide} {score.Ssim:0.0000}")));
        TestContext.WriteLine(text);
        Assert.IsEmpty(scores.Where(static score => score.Ssim < ChartCorpus.Thresholds.Median), text);
    }
}
