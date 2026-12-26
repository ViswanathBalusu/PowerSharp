// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Visual;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Rendering.Tests.Visual.Charts;

/// <summary>
/// Charts of the corpus in the two modes that PowerPoint does not have, against committed pictures (T17.33.04, TR-CHR-042): a chart of every kind with data labels, with patterns, dashes
/// and symbols, and with labels that move out of each other's way.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-CHR-042")]
[Requirement("FR-CHR-205")]
[Requirement("FR-CHR-207")]
public sealed class ChartModesVisualTests
{
    private const string Deck = "charts-labels";
    private const string ColorVisionSafe = "color-vision-safe";
    private const string LabelCollisions = "label-collisions";

    private static readonly string[] s_types =
    [
        "ClusteredColumn", "StackedColumn3D", "LineWithMarkers", "Line3D", "Pie", "BarOfPie", "StackedBar", "StackedArea", "StackedArea3D", "ScatterWithStraightLinesAndMarkers",
        "VolumeOpenHighLowClose", "Contour", "Doughnut", "Bubble", "FilledRadar", "Treemap", "BoxAndWhisker", "Waterfall", "Combination",
    ];

    // The colors of a surface are a scale, so it has no patterns, and the bubbles are of one series: the first one has none.
    private static readonly string[] s_withoutPatterns = ["Contour", "Bubble"];

    // The labels of these charts have room, are those of a pie, which PowerPoint moves itself, or have no free place.
    private static readonly string[] s_withoutMoves =
    [
        "ClusteredColumn", "StackedColumn3D", "Pie", "BarOfPie", "StackedBar", "StackedArea3D", "ScatterWithStraightLinesAndMarkers", "VolumeOpenHighLowClose", "Contour", "Doughnut", "Bubble",
        "Treemap", "BoxAndWhisker", "Waterfall", "Combination",
    ];

    public static IEnumerable<(string Type, string Mode)> Pictures => s_types.SelectMany(static type => new[] { (type, ColorVisionSafe), (type, LabelCollisions) });

    [TestMethod]
    [DynamicData(nameof(Pictures))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void AMode_LooksAsExpected(string type, string mode)
    {
        int slide = ChartCorpus.Slides.Single(item => item.Deck == Deck && item.Type == type).Slide;
        using Presentation deck = PowerPointRenders.Deck(Deck);
        var charts = new ChartRenderOptions { ColorVisionSafe = mode == ColorVisionSafe, ResolveLabelCollisions = mode == LabelCollisions };

        RgbaImage usual = Render(deck, slide, new RenderOptions { Fonts = TestFonts.Options });
        RgbaImage actual = Render(deck, slide, new RenderOptions { Fonts = TestFonts.Options, Charts = charts });

        bool same = usual.Pixels.AsSpan().SequenceEqual(actual.Pixels);
        Assert.AreEqual((mode == ColorVisionSafe ? s_withoutPatterns : s_withoutMoves).Contains(type), same, "Whether the mode leaves the chart as it is.");
        if (!same)
        {
            ExpectedPictures.AssertMatches("Charts", $"{type}-{mode}", actual);
        }
    }

    private static RgbaImage Render(Presentation deck, int slide, RenderOptions options)
    {
        var renderer = new ManagedRasterVisualRenderer(_ => deck, options);
        return renderer.Render(new VisualPage(Deck, "slide", slide), new VisualSettings(640, 96, "color"));
    }
}
