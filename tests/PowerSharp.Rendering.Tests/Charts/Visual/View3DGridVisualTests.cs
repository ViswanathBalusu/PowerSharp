// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Testing;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Rendering.Tests.Charts.Visual;

/// <summary>Twelve views of columns, surfaces and pies against PowerPoint's pictures (T17.27.05). <c>thresholds.json</c> names what does not reach the median of the spec, and why.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-CHR-029")]
public sealed class View3DGridVisualTests
{
    private const string Deck = "charts-view3d";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Deck_HasTwelveViewsOfEachType_AndEveryShape()
    {
        ChartCorpusSlide[] slides = [.. ChartCorpus.Slides.Where(static slide => slide.Deck == Deck)];

        Assert.AreEqual("12 12 12", string.Join(' ', slides.GroupBy(static slide => slide.Type).Select(static group => group.Count())));
        string[] shapes = ["Box", "Cylinder", "Cone", "ConeToMax", "Pyramid", "PyramidToMax"];
        Assert.IsEmpty(shapes.Except(slides.Select(static slide => slide.Variant.Split('-')[^1]), StringComparer.Ordinal));
    }

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    [DataRow("Bar3D")]
    [DataRow("Surface3D")]
    [DataRow("Pie3D")]
    public void Views_LookAsInPowerPoint(string kind)
    {
        ChartCorpusException? exception = Array.Find(ChartCorpus.Thresholds.Views, item => item.Subject == kind);

        (ChartCorpusSlide Slide, double Ssim)[] scores = ChartCorpus.Compare(ChartCorpus.Slides.Where(slide => slide.Deck == Deck && slide.Kind == kind));

        double median = Thresholds.Median(scores.Select(static score => score.Ssim));
        string text = string.Create(CultureInfo.InvariantCulture, $"{kind}: median {median:0.0000}\n") + string.Join('\n', scores.Select(static score => string.Create(CultureInfo.InvariantCulture, $"{score.Slide} {score.Ssim:0.0000}")));
        TestContext.WriteLine(text);
        Assert.HasCount(12, scores);
        Assert.IsGreaterThanOrEqualTo(exception?.Median ?? ChartCorpus.Thresholds.Median, median, text);
        Assert.IsTrue(exception is null || median < ChartCorpus.Thresholds.Median, "These views reach the median of the spec now: remove their exception from thresholds.json. " + text);
    }
}
