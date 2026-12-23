// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Rendering.Tests.Charts.Visual;

/// <summary>Every chart type against PowerPoint's pictures (T17.27.02). <c>thresholds.json</c> names the kinds that do not reach the median of the spec, and why.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-CHR-002")]
public sealed class ChartVisualTests
{
    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Kinds => ChartCorpus.Slides.Where(static slide => ChartCorpus.PresetDecks.Contains(slide.Deck)).Select(static slide => slide.Kind).Distinct().Order(StringComparer.Ordinal);

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void EveryKind_LooksAsInPowerPoint(string kind)
    {
        ChartCorpusException? exception = Array.Find(ChartCorpus.Thresholds.Kinds, item => item.Subject == kind);

        (ChartCorpusSlide Slide, double Ssim)[] scores = ChartCorpus.Compare(ChartCorpus.Slides.Where(slide => ChartCorpus.PresetDecks.Contains(slide.Deck) && slide.Kind == kind));

        double median = Thresholds.Median(scores.Select(static score => score.Ssim));
        string text = string.Create(CultureInfo.InvariantCulture, $"{kind}: median {median:0.0000} of {scores.Length}; lowest {string.Join(", ", scores.OrderBy(static score => score.Ssim).Take(3).Select(static score => $"{score.Slide} {score.Ssim:0.000}"))}");
        TestContext.WriteLine(text);
        Assert.IsGreaterThanOrEqualTo(exception?.Median ?? ChartCorpus.Thresholds.Median, median, text);
        Assert.IsTrue(exception is null || median < ChartCorpus.Thresholds.Median, "This kind reaches the median of the spec now: remove its exception from thresholds.json. " + text);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Thresholds_AreThoseOfTheSpec_AndEveryExceptionHasAReason()
    {
        Assert.AreEqual(Thresholds.Milestone2.TruthMedian, ChartCorpus.Thresholds.Median);
        foreach (ChartCorpusException exception in ChartCorpus.Thresholds.Kinds.Concat(ChartCorpus.Thresholds.Views))
        {
            Assert.IsLessThan(ChartCorpus.Thresholds.Median, exception.Median, exception.Subject);
            Assert.IsGreaterThan(40, exception.Reason.Length, exception.Subject);
        }

        Assert.IsEmpty(ChartCorpus.Thresholds.Kinds.Select(static item => item.Subject).Except(Kinds, StringComparer.Ordinal));
    }

    // The comparison must be able to fail: each of these is a fault that a reader would see.
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow("legend")]
    [DataRow("scale")]
    [DataRow("type")]
    public void AFault_IsFound(string fault)
    {
        const string Deck = "charts-default";
        using Presentation deck = PowerPointRenders.Deck(Deck);
        Slide slide = deck.Slides[0];
        Chart chart = slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
        switch (fault)
        {
            case "legend":
                chart.Legend!.Position = LegendPosition.Right;
                break;
            case "scale":
                ChartAxis values = chart.PlotArea.Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue);
                values.Scaling = values.Scaling with { Maximum = 12 };
                break;
            default:
                chart.Series[0].SetType(ChartType.Line);
                break;
        }

        double score = Ssim.Compute(ChartCorpus.Crop(PowerPointRenders.Reference(Deck, 1)), ChartCorpus.Crop(PowerPointRenders.Render(slide)));

        Assert.IsLessThan(ChartCorpus.Thresholds.Median, score);
    }
}
