// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>Four categories on 200 pt; a line is 12 pt high.</summary>
[TestClass]
public sealed class MultiLevelLabelLayoutTests
{
    private static readonly ImmutableArray<CategoryGroup> s_halves = [new(1, 0, 2, "A"), new(1, 2, 2, "B")];

    // The first row ends at 20; one of 12 with the distances 6 and 1 follows.
    [TestMethod]
    public void LayOut_TwoLevels_CentersTheGroups()
    {
        OuterLevels levels = LayOut([s_halves]);

        AssertLabels("A 50 26|B 150 26", levels);
        AssertDividers("0 39|100 39|200 39", levels);
        Assert.AreEqual(39, levels.Depth, 0.01);
    }

    [TestMethod]
    public void LayOut_ThreeLevels_HasLongerLinesAtOuterGroups()
    {
        OuterLevels levels = LayOut([s_halves, [new CategoryGroup(2, 0, 4, "Year")]]);

        AssertLabels("A 50 26|B 150 26|Year 100 45", levels);
        AssertDividers("0 58|100 39|200 58", levels);
    }

    [TestMethod]
    public void LayOut_GroupWithoutText_HasLinesOnly()
    {
        OuterLevels levels = LayOut([[new CategoryGroup(1, 0, 1, null), new CategoryGroup(1, 1, 3, "B")]]);

        AssertLabels("B 125 26", levels);
        AssertDividers("0 39|50 39|200 39", levels);
    }

    // A group is 100 pt wide, which is 20 characters.
    [TestMethod]
    public void LayOut_LongText_WrapsInItsGroup()
    {
        OuterLevels levels = LayOut([[new CategoryGroup(1, 0, 2, "aaaa bbbb cccc dddd eeee"), new CategoryGroup(1, 2, 2, "B")]]);

        Assert.AreEqual(2, levels.Labels[0].Text.LineCount);
        Assert.AreEqual(51, levels.Depth, 0.01);
    }

    [TestMethod]
    public void LayOut_VerticalAxis_TurnsTheLabels()
    {
        Assert.AreEqual(-90, LayOut([s_halves], isHorizontal: false).Labels[0].Text.RotationDegrees);
    }

    [TestMethod]
    public void Join_PutsOuterTextsBelowTheFirstOfTheirGroup()
    {
        ChartTestDeck.AssertItems("a\nA|b|c\nB|d", MultiLevelLabelLayout.Join(["a", "b", "c", "d"], [s_halves]));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Draw_LevelsOfTheModel_AreShown(bool isJoined)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 4);
        chart.Series[0].Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$B$5", 4, ["Q1", "Q2", "Q1", "Q2"], ["2024", null, "2025", null]));
        ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!;
        (axis.NoMultiLevelLabels, axis.MajorTickMark) = (isJoined, TickMark.None);

        ChartPlacedAxis placed = deck.LayOut(chart).PlacedAxes[0];

        ChartTestDeck.AssertItems(isJoined ? "Q1\n2024|Q2|Q1\n2025|Q2" : "Q1|Q2|Q1|Q2|2024|2025", placed.Labels.Select(static label => label.Text.Input.Text));
        Assert.AreEqual(isJoined ? 0 : 3, placed.Dividers.Length);
    }

    // With tick marks there is also a line between two categories of a group, to the end of the first row.
    [TestMethod]
    public void Draw_TickMarks_AddLinesBetweenCategories()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 4);
        chart.Series[0].Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$B$5", 4, ["Q1", "Q2", "Q1", "Q2"], ["2024", null, "2025", null]));
        ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!;
        (axis.NoMultiLevelLabels, axis.MajorTickMark) = (false, TickMark.Outside);

        // Rows of 12 + 6.667 + 0.75 pt.
        ChartTestDeck.AssertItems("19.42|19.42|38.83|38.83|38.83", deck.LayOut(chart).PlacedAxes[0].Dividers.Select(static divider => Math.Round(divider.Depth, 2)).Order().Select(static depth => depth.ToString(CultureInfo.InvariantCulture)));
    }

    private static OuterLevels LayOut(ImmutableArray<ImmutableArray<CategoryGroup>> levels, bool isHorizontal = true)
    {
        using var deck = new ChartTestDeck();
        var mapper = new AxisPositionMapper(new ResolvedAxis(AxisRole.PrimaryCategory, null, 4, false), 200, CrossBetween.Between, false, new DateSerialCalendar(false));
        return MultiLevelLabelLayout.LayOut(levels, ChartTestDeck.Style(), mapper, isHorizontal, 20, 6, 1, 200, new CategoryLabelFitter(deck.NewMeasurer(deck.AddChart())));
    }

    private static void AssertLabels(string expected, OuterLevels levels)
    {
        ChartTestDeck.AssertItems(expected, levels.Labels.Select(static label => string.Create(CultureInfo.InvariantCulture, $"{label.Text.Input.Text} {label.Center:0.##} {label.Offset:0.##}")));
    }

    private static void AssertDividers(string expected, OuterLevels levels)
    {
        ChartTestDeck.AssertItems(expected, levels.Dividers.Select(static divider => string.Create(CultureInfo.InvariantCulture, $"{divider.Position:0.##} {divider.Depth:0.##}")));
    }
}
