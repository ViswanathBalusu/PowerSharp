// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>An inner plot area of 200 x 100 at (100, 50) with a band of 20 pt; a text of two characters has a box of 16 x 15.</summary>
[TestClass]
public sealed class AxisTitleLayoutTests
{
    private static readonly ChartRect s_inner = new(100, 50, 200, 100);

    [TestMethod]
    [DataRow(AxisPosition.Bottom, 192.0, 170.0, 16.0, 15.0)]
    [DataRow(AxisPosition.Top, 192.0, 15.0, 16.0, 15.0)]
    [DataRow(AxisPosition.Left, 65.0, 92.0, 15.0, 16.0)]
    [DataRow(AxisPosition.Right, 320.0, 92.0, 15.0, 16.0)]
    public void PlaceTitle_IsBehindTheBandInTheMiddle(AxisPosition side, double x, double y, double width, double height)
    {
        using var deck = new ChartTestDeck();
        AxisTitleBlocks blocks = Measure(deck, side, "ab", null);

        ChartTestDeck.AssertRect(AxisTitleLayout.PlaceTitle(blocks, side, s_inner, 20, new ChartLayoutParameters()), x, y, width, height);
        Assert.AreEqual(15, AxisTitleLayout.GetDepth(blocks, new ChartLayoutParameters()), 0.02);
        Assert.AreEqual(side is AxisPosition.Left or AxisPosition.Right ? -90 : 0, blocks.Title!.RotationDegrees);
    }

    // The unit is at the right or upper end, and the title 6 pt behind it.
    [TestMethod]
    [DataRow(AxisPosition.Bottom, 284.0, 170.0, 192.0, 191.0)]
    [DataRow(AxisPosition.Top, 284.0, 15.0, 192.0, -6.0)]
    [DataRow(AxisPosition.Left, 65.0, 50.0, 44.0, 92.0)]
    [DataRow(AxisPosition.Right, 320.0, 50.0, 341.0, 92.0)]
    public void PlaceUnit_IsBetweenLabelsAndTitle(AxisPosition side, double x, double y, double titleX, double titleY)
    {
        using var deck = new ChartTestDeck();
        AxisTitleBlocks blocks = Measure(deck, side, "ab", "cd");
        var parameters = new ChartLayoutParameters();
        ChartRect unit = AxisTitleLayout.PlaceUnit(blocks, side, s_inner, 20, parameters);
        ChartRect title = AxisTitleLayout.PlaceTitle(blocks, side, s_inner, 20, parameters);

        Assert.AreEqual(x, unit.X, 0.02);
        Assert.AreEqual(y, unit.Y, 0.02);
        Assert.AreEqual(titleX, title.X, 0.02);
        Assert.AreEqual(titleY, title.Y, 0.02);
        Assert.AreEqual(36, AxisTitleLayout.GetDepth(blocks, parameters), 0.02);
    }

    [TestMethod]
    [DataRow(BuiltInDisplayUnit.Millions, "Millions")]
    [DataRow(BuiltInDisplayUnit.TenThousands, "x 10000")]
    public void UnitLabel_WithoutText_HasTheNameOfTheUnit(BuiltInDisplayUnit unit, string expected)
    {
        Assert.AreEqual(expected, BuildUnit(new DisplayUnits(unit, showLabel: true)));
    }

    [TestMethod]
    public void UnitLabel_OwnTextOrFactor_IsShown()
    {
        var own = new DisplayUnits(BuiltInDisplayUnit.Millions, showLabel: true);
        own.Label!.SetText("in Mio.");

        Assert.AreEqual("in Mio.", BuildUnit(own));
        Assert.AreEqual("x 250", BuildUnit(new DisplayUnits(250, showLabel: true)));
        Assert.IsNull(BuildUnit(new DisplayUnits(BuiltInDisplayUnit.Millions, showLabel: false)));
    }

    // PowerPoint draws the title of a deleted axis, and leaves it at the axis when the labels are at the other side.
    [TestMethod]
    [DataRow(true, TickLabelPosition.NextTo)]
    [DataRow(false, TickLabelPosition.High)]
    public void Layout_Title_StaysAtTheAxis(bool isDeleted, TickLabelPosition labels)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
        _ = axis.SetTitle("ab");
        (axis.IsDeleted, axis.TickLabelPosition) = (isDeleted, labels);

        ChartFrameLayout layout = deck.LayOut(chart);

        Assert.AreEqual(11, layout.AxisTitles.Single().Title.Bounds.X, 0.02);
        Assert.AreEqual(layout.PlotInner.X, layout.AxisTitles.Single().Title.Bounds.Right, 0.02);
    }

    private static string? BuildUnit(DisplayUnits units)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.DisplayUnits = units;
        return ChartRenderInputBuilder.Build(chart).FindAxis(AxisRole.PrimaryValue)!.UnitLabel?.Text.Text;
    }

    private static AxisTitleBlocks Measure(ChartTestDeck deck, AxisPosition side, string? title, string? unit)
    {
        Chart chart = deck.AddColumns();
        ChartAxisInput axis = ChartRenderInputBuilder.Build(chart).FindAxis(AxisRole.PrimaryValue)! with { Position = side, Title = Text(title), UnitLabel = Text(unit) };
        return AxisTitleLayout.Measure(axis, new ChartRect(0, 0, 500, 300), deck.NewMeasurer(chart), new ChartLayoutParameters());

        static ChartTitleInput? Text(string? text)
        {
            return text is null ? null : new ChartTitleInput(new ChartTextInput(text, ChartTestDeck.Style()), false, null, ChartElementStyle.None);
        }
    }
}
