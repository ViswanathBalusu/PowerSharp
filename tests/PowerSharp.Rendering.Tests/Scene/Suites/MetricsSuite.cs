// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>
/// The metrics of pages (T24.25.08, TR-SCN-016): snapshots of the display lists with their metrics, and next to them the bounds and overflow values that spec 24
/// section 6.18 gives by hand, for what the layout lint rules measure.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-016")]
public sealed class MetricsSuite
{
    [TestMethod]
    [Requirement("FR-SCN-454")]
    public void Group_MatchesItsSnapshots()
    {
        SuiteRunner.Run("metrics", withMetrics: true);
    }

    /// <summary>The share of the area that lies outside of the slide of 960 by 540 points.</summary>
    [TestMethod]
    [DataRow("inside", 0.0)]
    [DataRow("left", 0.25)]
    [DataRow("right", 0.7)]
    [DataRow("top", 0.1)]
    [DataRow("wide", 0.52)]
    [DataRow("beside", 1.0)]
    public void OffPage_IsTheShareOutside(string name, double expected)
    {
        using SuitePage page = SuiteRunner.Open("metrics", "OffPage");

        Assert.AreEqual(expected, page.MetricsOf(name).OffPageFraction, 1e-4);
    }

    /// <summary>
    /// Boxes of 100 by 50, lines of 6 points: half of the line, times the miter limit up to 10. The shadow is moved right by 10. The display
    /// list has two thirds of its blur of 4 (spec 10 section 6.12) and counts 1.5 times that, which is 4 again; the glow reaches 5. The box that is turned by 30° has the width 100 cos 30° + 50 sin 30°. The head of the arrow is 5 lines wide.
    /// </summary>
    [TestMethod]
    [DataRow("turned", 44.2, 28.35, 111.6, 93.3, 44.2, 28.35, 111.6, 93.3)]
    [DataRow("round", 200, 50, 100, 50, 197, 47, 106, 56)]
    [DataRow("miter", 350, 50, 100, 50, 341, 41, 118, 68)]
    [DataRow("miterOverTheCap", 500, 50, 100, 50, 470, 20, 160, 110)]
    [DataRow("shadow", 700, 50, 100, 50, 700, 46, 114, 58)]
    [DataRow("glow", 50, 200, 100, 50, 45, 195, 110, 60)]
    [DataRow("arrow", 200, 220, 100, 0, 197, 205, 106, 30)]
    [DataRow("group", 350, 200, 250, 150, 350, 200, 253, 153)]
    public void Extents_CountLinesEffectsAndChildren(string name, double x, double y, double width, double height, double visualX, double visualY, double visualWidth, double visualHeight)
    {
        using SuitePage page = SuiteRunner.Open("metrics", "Extents");

        ElementMetrics metrics = page.MetricsOf(name);

        AssertBox(x, y, width, height, metrics.GeometryBounds);
        AssertBox(visualX, visualY, visualWidth, visualHeight, metrics.VisualBounds);
    }

    /// <summary>
    /// Four words on a line each are 96 points high in 60, so 36 are too many. From the top, two lines fit; from the bottom as well; from the middle the text starts 18
    /// above the box, and the two lines in the middle fit. Lines that are cut off count as lines.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-452")]
    [DataRow("fits", 2, 0, 0)]
    [DataRow("top", 4, 36, 2)]
    [DataRow("middle", 4, 36, 2)]
    [DataRow("bottom", 4, 36, 2)]
    [DataRow("clipped", 4, 36, 2)]
    public void Overflow_IsMeasuredInPointsAndLines(string name, int lines, double points, int linesOutside)
    {
        using SuitePage page = SuiteRunner.Open("metrics", "Overflow");

        TextMetrics text = page.MetricsOf(name).Text!;

        Assert.AreEqual(lines, text.LineCount);
        Assert.AreEqual(points, text.OverflowPoints, 0.01);
        Assert.AreEqual(linesOutside, text.OverflowLines);
        Assert.AreEqual(20, text.MinFontSize, 0.001);
        Assert.AreEqual(60, text.AvailableBounds.Height, 0.01);
    }

    private static void AssertBox(double x, double y, double width, double height, RectangleF actual)
    {
        Assert.AreEqual(x, actual.Left, 0.01, $"{actual}");
        Assert.AreEqual(y, actual.Top, 0.01, $"{actual}");
        Assert.AreEqual(width, actual.Width, 0.01, $"{actual}");
        Assert.AreEqual(height, actual.Height, 0.01, $"{actual}");
    }
}
