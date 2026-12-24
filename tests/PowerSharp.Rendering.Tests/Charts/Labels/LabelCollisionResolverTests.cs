// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.33.03, FR-CHR-207. The plot area is 50 to 450 and 30 to 270; a label of one digit is 11 by 15 points.</summary>
[TestClass]
[Requirement("FR-CHR-207")]
public sealed class LabelCollisionResolverTests
{
    // Two lines through the same points: the second label finds its place on the other side.
    [TestMethod]
    public void EqualPoints_TakeTheNextPositions()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = AddLines(deck, [5], [5], [5]);

        Assert.AreEqual("5@255.5,142.5|5@255.5,142.5|5@255.5,142.5", List(deck, group, resolves: false));

        PlacedDataLabels labels = Place(deck, group, resolves: true);
        Assert.IsEmpty(labels.FindOverlaps());
        Assert.AreEqual("5@255.5,142.5", LabelTestChart.List(labels).Split('|')[0], "the first label stays");
        CollectionAssert.AllItemsAreUnique(labels.Labels.Select(static label => label.Label.Position).ToArray());
    }

    [TestMethod]
    public void ManySolvableLabels_CoverNothingAfterwards_AndEveryTimeTheSame()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = AddLines(deck, [2, 4, 6, 8], [2.1, 4.1, 6.1, 8.1], [2.3, 4.3, 6.3, 8.3]);

        Assert.IsNotEmpty(Place(deck, group, resolves: false).FindOverlaps());
        Assert.IsEmpty(Place(deck, group, resolves: true).FindOverlaps());
        Assert.AreEqual(List(deck, group, resolves: true), List(deck, group, resolves: true));
    }

    // The columns of a stack have three positions, and both parts are too small for their labels.
    [TestMethod]
    public void AStack_IsSolvedByAStepToTheSide()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false) { Grouping = BarGrouping.Stacked, Overlap = 100 });
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 0.1));
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 2, null, 0.1));

        PlacedDataLabels labels = Place(deck, group, resolves: true);

        // 0.1 has three characters and a box of 21 points, so that four steps of 3 points are not enough.
        Assert.HasCount(1, labels.FindOverlaps());
        Assert.AreEqual(List(deck, group, resolves: false), LabelTestChart.List(labels), "without a free place the labels stay");
    }

    [TestMethod]
    public void AHorizontalBar_StepsUpOrDown()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false) { GapWidth = 0 }, isHorizontal: true);
        group.Direction = BarDirection.Bar;

        // 20 bars of 12 points with labels of 15.
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, [.. Enumerable.Repeat((double?)5, 20)]), DataLabelPosition.OutsideEnd);

        PlacedDataLabels labels = Place(deck, group, resolves: true);

        Assert.IsLessThan(Place(deck, group, resolves: false).FindOverlaps().Count, labels.FindOverlaps().Count);
    }

    [TestMethod]
    public void ALabel_LeavesTheTitleFree()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = AddLines(deck, [9.9]);
        ChartTitle title = group.Chart.SetTitle("Title");
        title.Overlay = true;
        ChartLayout layout = deck.GetLayout(group.Chart, Options(resolves: true));
        ChartLayout usual = deck.GetLayout(group.Chart, Options(resolves: false));

        Assert.IsTrue(Covers(usual));
        Assert.IsFalse(Covers(layout));
    }

    [TestMethod]
    public void EveryMove_IsInTheTrace()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = AddLines(deck, [5], [5]);

        ChartLayoutDecision[] moves = [.. deck.GetLayout(group.Chart, Options(resolves: true)).Trace.Where(static item => item.Kind == ChartDecisionKind.LabelMoved)];

        Assert.HasCount(1, moves);
        CollectionAssert.Contains(moves[0].RefSteps.ToArray(), "series:1");
        Assert.IsGreaterThan(0, moves[0].Measured["distance"]);
        Assert.IsFalse(deck.GetLayout(group.Chart, Options(resolves: false)).Trace.Any(static item => item.Kind == ChartDecisionKind.LabelMoved));
    }

    // A small distance makes the line show: the label is 3 points from the symbol.
    [TestMethod]
    [DataRow(1, true)]
    [DataRow(50, false)]
    public void AMovedLabel_HasALineWhenItIsFar(double distance, bool hasLine)
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = AddLines(deck, [5], [5], [5]);
        var parameters = new ChartRenderParameters { Layout = new ChartLayoutParameters { LeaderLineMinDistance = distance } };

        PlacedDataLabels labels = Place(deck, group, resolves: true, parameters);

        Assert.IsNull(labels.Labels[0].Leader, "the label that stays has none");
        Assert.IsNull(labels.Labels[1].Leader, "the nearest free place is on the point");
        Assert.AreEqual(hasLine, labels.Labels[2].Leader is not null);
        Assert.IsNotNull(labels.Labels[2].LeaderStyle);
    }

    [TestMethod]
    public void AManualLabelAndThoseOfAPie_Stay()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup lines = AddLines(deck, [5], [5]);
        lines.Series[1].DataLabels!.GetOrCreateLabel(0).Layout = new ManualLayout { X = 0.001, Y = 0 };
        string[] usual = List(deck, lines, resolves: false).Split('|');
        string[] resolved = List(deck, lines, resolves: true).Split('|');

        Assert.AreEqual(usual[1], resolved[1], "the file moves this label");
        Assert.AreNotEqual(usual[0], resolved[0], "so the other one gives way");

        using var second = new ChartTestDeck();
        PieChartGroup pie = FamilyTestChart.AddRound(second, new PieChartGroup(is3D: false));
        _ = LabelTestChart.ShowValues(ChartTestDeck.AddSeries(pie, 0, "A", 100, 1, 1, 1), DataLabelPosition.OutsideEnd);
        Assert.AreEqual(List(second, pie, resolves: false), List(second, pie, resolves: true));
    }

    // The mode is off unless somebody asks for it, and then a chart without collisions looks as before.
    [TestMethod]
    public void TheDefault_AndAChartWithoutCollisions_AreUnchanged()
    {
        using var deck = new ChartTestDeck();
        _ = AddLines(deck, [2, 5, 8]);

        string expected = TestSceneEnvironment.Text(deck.Build());

        Assert.AreEqual(expected, TestSceneEnvironment.Text(deck.Build(new RenderOptions { Charts = new ChartRenderOptions { ResolveLabelCollisions = true } })));
    }

    private static LineChartGroup AddLines(ChartTestDeck deck, params double[][] series)
    {
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
        foreach (double[] values in series)
        {
            _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, null, 1, [.. values.Select(static value => (double?)value)]));
        }

        return group;
    }

    private static bool Covers(ChartLayout layout)
    {
        ChartBox title = layout.Title!.Bounds;
        ChartBox label = layout.Series[0].Points[0].Label!.Text.Bounds;
        return title.X < label.Right && label.X < title.Right && title.Y < label.Bottom && label.Y < title.Bottom;
    }

    private static ChartLayoutOptions Options(bool resolves)
    {
        return new ChartLayoutOptions { IncludeTrace = true, Charts = new ChartRenderOptions { ResolveLabelCollisions = resolves } };
    }

    private static string List(ChartTestDeck deck, ChartGroup group, bool resolves)
    {
        return LabelTestChart.List(Place(deck, group, resolves));
    }

    private static PlacedDataLabels Place(ChartTestDeck deck, ChartGroup group, bool resolves, ChartRenderParameters? parameters = null)
    {
        ChartRenderInput input = ChartRenderInputBuilder.Build(group.Chart);
        ImmutableArray<ChartGroupRun> groups = ChartRun.LayOutGroups(input, deck.LayOut(group.Chart, input), deck.NewMeasurer(group.Chart), parameters ?? ChartRenderParameters.Default, CancellationToken.None, resolvesLabels: resolves);
        return groups[0].Analysis!.Labels!;
    }
}
