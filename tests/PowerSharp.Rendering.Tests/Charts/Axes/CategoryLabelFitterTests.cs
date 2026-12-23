// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>A character is 5 pt wide and a line 12 pt high.</summary>
[TestClass]
public sealed class CategoryLabelFitterTests
{
    [TestMethod]
    [DataRow("abcd", 20.0, 0.0, 1, 12.0, DisplayName = "One line")]
    [DataRow("abcd efgh", 25.0, 0.0, 1, 24.0, DisplayName = "Words on two lines")]
    [DataRow("ab cd ef gh ij", 10.0, 0.0, 1, 60.0, DisplayName = "As many lines as there are words")]
    [DataRow("abcdefgh", 17.0, -45.0, 1, 36.77, DisplayName = "45 degrees: (40 + 12) x 0.7071")]
    [DataRow("abcdefgh", 16.0, -90.0, 1, 40.0, DisplayName = "90 degrees")]
    [DataRow("abcdefgh", 10.0, -45.0, 2, 36.77, DisplayName = "Every second one")]
    [DataRow("abcdefgh", 3.0, -90.0, 4, 40.0, DisplayName = "Every fourth one upright before every sixth one at 45 degrees")]
    public void Fit_Horizontal_TakesTheFirstStepThatFits(string label, double slot, double rotation, int skip, double extent)
    {
        CategoryLabelFit fit = Fit(label, slot);

        Assert.AreEqual(rotation, fit.Rotation);
        Assert.AreEqual(skip, fit.Skip);
        Assert.AreEqual(extent, fit.Extent, 0.02);
    }

    // At 30 degrees a label needs its own 40 x cos 30 + 12 x sin 30 = 40.6 pt, which is less than 12 x cos 30 / sin 30 / sin 30 = 41.6; at 0 degrees it needs its width.
    [TestMethod]
    [DataRow(30.0, 10.0, 5, 30.39)]
    [DataRow(-90.0, 10.0, 2, 40.0)]
    [DataRow(0.0, 15.0, 3, 12.0)]
    public void Fit_DeclaredRotation_IsKept(double rotation, double slot, int skip, double extent)
    {
        CategoryLabelFit fit = Fit("abcdefgh", slot, rotation: rotation);

        Assert.AreEqual(rotation, fit.Rotation);
        Assert.AreEqual(skip, fit.Skip);
        Assert.AreEqual(extent, fit.Extent, 0.02);
    }

    [TestMethod]
    [DataRow(1, -90.0)]
    [DataRow(4, -45.0)]
    [DataRow(8, 0.0)]
    public void Fit_DeclaredSkip_IsKept(int skip, double rotation)
    {
        CategoryLabelFit fit = Fit("abcdefgh", 5, skip: skip);

        Assert.AreEqual(skip, fit.Skip);
        Assert.AreEqual(rotation, fit.Rotation);
    }

    [TestMethod]
    [DataRow(30.0, 1, 2, 20.0, DisplayName = "Two lines in the slot")]
    [DataRow(12.0, 1, 1, 25.0, DisplayName = "One line that is cut")]
    [DataRow(5.0, 3, 1, 25.0, DisplayName = "Every third one")]
    public void Fit_Vertical_WrapsAndSkips(double slot, int skip, int lines, double extent)
    {
        CategoryLabelFit fit = Fit("abcd efgh", slot, isHorizontal: false, maxExtent: 25);

        Assert.AreEqual(0, fit.Rotation);
        Assert.AreEqual(skip, fit.Skip);
        Assert.AreEqual(lines, fit.MaxLines);
        Assert.AreEqual(extent, fit.Extent, 0.02);
    }

    [TestMethod]
    public void Fit_LongText_EndsWithAnEllipsis()
    {
        using var deck = new ChartTestDeck();
        var fitter = new CategoryLabelFitter(deck.NewMeasurer(deck.AddChart()));
        ChartTextStyle style = ChartTestDeck.Style();
        CategoryLabelFit fit = fitter.Fit(new CategoryLabelRequest(["abcdefghijklmnopqrst"], style, 12, true, 30));

        Assert.AreEqual(30, fit.Extent, 0.02);
        Assert.AreEqual("abcde\u2026", fitter.GetBlock("abcdefghijklmnopqrst", style, fit).Input.Text);
    }

    [TestMethod]
    public void Fit_Dates_DoNotWrap()
    {
        using var deck = new ChartTestDeck();
        var fitter = new CategoryLabelFitter(deck.NewMeasurer(deck.AddChart()));

        Assert.AreEqual(-45, fitter.Fit(new CategoryLabelRequest(["2024-01-01"], ChartTestDeck.Style(), 30, true, 100, CanWrap: false)).Rotation);
        Assert.AreEqual(0, fitter.Fit(new CategoryLabelRequest(["2024-01-01"], ChartTestDeck.Style(), 30, true, 100)).Rotation);
    }

    // Labels below extended charts, as measured in PowerPoint. A character is 5 points wide.
    [TestMethod]
    [DataRow("abcdefgh", 45.0, 0.0, 12.0, 0.0, DisplayName = "One row: 40 + 0.3 x 12 <= 45")]
    [DataRow("abcdefgh", 42.0, 0.0, 24.96, 12.96, DisplayName = "Two rows for want of a gap")]
    [DataRow("abcdefgh", 30.0, 0.0, 24.96, 12.96, DisplayName = "Two rows: 40 <= 1.35 x 30")]
    [DataRow("abcdefgh", 28.0, -30.0, 30.39, 0.0, DisplayName = "30 degrees: 40 x 0.866 + 12 x 0.5 = 40.6 <= 1.54 x 28")]
    [DataRow("abcdefgh", 21.0, -60.0, 40.64, 0.0, DisplayName = "60 degrees: 40 x 0.5 + 12 x 0.866 = 30.4 <= 1.54 x 21")]
    [DataRow("abcdefgh", 15.0, -90.0, 40.0, 0.0, DisplayName = "90 degrees")]
    [DataRow("abcdefghijklmnop", 15.0, -90.0, 60.0, 0.0, DisplayName = "Cut at 60 points")]
    [DataRow("abcd efgh ijkl", 15.0, -90.0, 50.0, 0.0, DisplayName = "Cut after a word: nine characters and the ellipsis")]
    public void FitExtended_TakesTheFirstStepThatFits(string label, double slot, double rotation, double extent, double rowOffset)
    {
        using var deck = new ChartTestDeck();
        var request = new CategoryLabelRequest([label], ChartTestDeck.Style(), slot, true, 60);

        CategoryLabelFit fit = new CategoryLabelFitter(deck.NewMeasurer(deck.AddChart())).FitExtended(request, ChartRenderParameters.Default.ExtendedLayout);

        Assert.AreEqual(rotation, fit.Rotation);
        Assert.AreEqual(extent, fit.Extent, 0.02);
        Assert.AreEqual(rowOffset, fit.RowOffset, 0.01);
    }
    private static CategoryLabelFit Fit(string label, double slot, double? rotation = null, int? skip = null, bool isHorizontal = true, double maxExtent = 200)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!;
        axis.TickLabelRotation = rotation is { } degrees ? Angle.FromDegrees(degrees) : null;
        var style = new ChartTextStyle(10, false, ChartTestDeck.Solid(0), axis.TextFormat);
        return new CategoryLabelFitter(deck.NewMeasurer(chart)).Fit(new CategoryLabelRequest([.. Enumerable.Repeat(label, 100)], style, slot, isHorizontal, maxExtent, skip));
    }
}
