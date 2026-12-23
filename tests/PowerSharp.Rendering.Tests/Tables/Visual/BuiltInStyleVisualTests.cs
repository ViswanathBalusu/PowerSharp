// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Tables.Visual;

/// <summary>Every built-in style in every variant against PowerPoint (spec 13, RR-TBL-016, TR-TBL-002).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-TBL-016")]
public sealed class BuiltInStyleVisualTests
{
    private static readonly string[] s_variants = ["default", "firstRow", "firstColumn", "lastRow", "lastColumn", "bandedRows", "bandedColumns", "all"];

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<int> Slides => Enumerable.Range(1, 74);

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DynamicData(nameof(Slides))]
    public void EveryVariant_LooksAsInPowerPoint(int number)
    {
        // Text alone, a text box of the same strings against PowerPoint, scores 0.87 to 0.90: the glyphs are smoothed in another way.
        Compare("table-render-styles", number, 0.85);
    }

    // The same tables with empty cells: the fills and the borders alone. What stays below 0.98 is the smoothing of 1 pt lines, which PowerPoint draws one pixel wide.
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DynamicData(nameof(Slides))]
    public void EveryVariant_WithoutText_HasTheFillsAndBordersOfPowerPoint(int number)
    {
        Compare("table-render-chrome", number, 0.975);
    }

    private void Compare(string feature, int number, double floor)
    {
        using Presentation deck = TableVisuals.Deck(feature);
        double[] reference = TableVisuals.Reference(feature + "-reference", number);
        double[] ours = TableVisuals.Render(deck.Slides[number - 1]);
        var below = new List<string>();
        double worst = 1;
        for (int variant = 0; variant < 8; variant++)
        {
            double score = TableVisuals.Ssim(ours, reference, (8 + (236 * (variant % 4))) * 4 / 3, (32 + (260 * (variant / 4))) * 4 / 3, 236 * 4 / 3, 130 * 4 / 3);
            worst = Math.Min(worst, score);
            if (score < 0.98)
            {
                below.Add(string.Create(CultureInfo.InvariantCulture, $"{s_variants[variant]} {score:F4}"));
            }
        }

        if (below.Count > 0)
        {
            TableVisuals.WriteDiff(TestContext, feature + "-" + number.ToString(CultureInfo.InvariantCulture), ours, reference);
        }

        TableVisuals.Judge(worst, floor, $"Below SSIM 0.98: {string.Join(", ", below)}. When only header or banded variants differ, look at the region precedence (spec 13 section 6.3).");
    }
}
