// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Visual;

/// <summary>
/// The boxes and scales of <see cref="ChartLayout"/> against those that PowerPoint reports for the same charts (T17.27.03): the edges of the plot area within 1.5 points, title and
/// legend within 2 points, scales equal. PowerPoint reports nothing for the extended types.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-CHR-010")]
[Requirement("TR-CHR-021")]
public sealed class ChartLayoutBoxTests
{
    private const double PlotTolerance = 1.5;
    private const double TextTolerance = 2;

    // The object model measures from a point 4 points right of and below the corner of the frame: a plot area without margins starts there at -4.
    private const double Origin = 4;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow("charts-default")]
    [DataRow("charts-labels")]
    [DataRow("charts-axes")]
    [DataRow("charts-title-legend")]
    [DataRow("charts-view3d")]
    public void Boxes_AreThoseOfPowerPoint(string deckName)
    {
        using Presentation deck = PowerPointRenders.Deck(deckName);
        ChartCorpusSlide[] slides = [.. ChartCorpus.Slides.Where(slide => slide.Deck == deckName && slide.Kind != "Extended")];
        HashSet<int> exceptions = [.. ChartCorpus.Thresholds.Boxes.Where(item => item.Deck == deckName).Select(static item => item.Slide)];

        (ChartCorpusSlide Slide, string[] Faults)[] results = [.. slides.Select(slide => (slide, FindFaults(ChartCorpus.Boxes(slide), GetLayout(deck, slide))))];

        string text = string.Join('\n', results.Where(static item => item.Faults.Length > 0).Select(static item => $"{item.Slide}: {string.Join("; ", item.Faults)}"));
        TestContext.WriteLine($"{results.Length} charts\n{text}");
        Assert.IsGreaterThan(20, results.Length);
        CollectionAssert.AreEquivalent(exceptions.ToArray(), results.Where(static item => item.Faults.Length > 0).Select(static item => item.Slide.Slide).ToArray(), text);
    }

    private static ChartLayout GetLayout(Presentation deck, ChartCorpusSlide slide)
    {
        return deck.Slides[slide.Slide - 1].Shapes.Shapes.OfType<ChartFrame>().Single().GetActualLayout();
    }

    private static string[] FindFaults(JsonElement expected, ChartLayout actual)
    {
        List<string> faults = [];
        Compare("plot area", "plotInner", actual.PlotAreaInner, PlotTolerance);
        Compare("title", "title", actual.Title?.Bounds, TextTolerance);
        Compare("legend", "legend", actual.Legend?.Bounds, TextTolerance);
        if (expected.TryGetProperty("valueAxes", out JsonElement axes))
        {
            foreach (JsonElement axis in axes.EnumerateArray())
            {
                AxisRole role = axis.GetProperty("group").GetInt32() == 1 ? AxisRole.PrimaryValue : AxisRole.SecondaryValue;
                double[] scale = [axis.GetProperty("minimum").GetDouble(), axis.GetProperty("maximum").GetDouble(), axis.GetProperty("majorUnit").GetDouble()];
                AxisLayout? own = actual.Axes.FirstOrDefault(item => item.Role == role);
                double[] ownScale = own is null ? [] : [own.Scale.Minimum, own.Scale.Maximum, own.Scale.MajorUnit];
                if (ownScale.Length != scale.Length || ownScale.Zip(scale).Any(static pair => Math.Abs(pair.First - pair.Second) > 1e-9))
                {
                    faults.Add(string.Create(CultureInfo.InvariantCulture, $"scale of {role} {string.Join('/', ownScale)}, not {string.Join('/', scale)}"));
                }
            }
        }

        return [.. faults];

        void Compare(string label, string name, ChartBox? box, double tolerance)
        {
            if (!expected.TryGetProperty(name, out JsonElement reference))
            {
                if (box is not null && name != "plotInner")
                {
                    faults.Add(label + " is not in PowerPoint");
                }

                return;
            }

            if (box is not { } own)
            {
                faults.Add(label + " is missing");
                return;
            }

            double Side(string side)
            {
                return reference.GetProperty(side).GetDouble();
            }

            double[] differences =
            [
                own.X.ToPoints() - Origin - Side("left"),
                own.Y.ToPoints() - Origin - Side("top"),
                (own.X + own.Width).ToPoints() - Origin - Side("left") - Side("width"),
                (own.Y + own.Height).ToPoints() - Origin - Side("top") - Side("height"),
            ];
            if (differences.Any(difference => Math.Abs(difference) > tolerance))
            {
                faults.Add($"{label} {string.Join('/', differences.Select(static value => value.ToString("0.0", CultureInfo.InvariantCulture)))}");
            }
        }
    }
}
