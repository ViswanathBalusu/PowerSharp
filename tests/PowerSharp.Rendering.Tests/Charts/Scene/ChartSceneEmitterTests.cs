// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Tables;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

[TestClass]
public sealed class ChartSceneEmitterTests
{
    [TestMethod]
    public void Emit_Steps_AreInTheOrderOfTheSpec()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.Format.Fill = ChartTestDeck.Solid(100);
        chart.PlotArea.Format.Fill = ChartTestDeck.Solid(101);
        chart.SetTitle("T").Format.Fill = ChartTestDeck.Solid(103);
        chart.ShowLegend().Format.Fill = ChartTestDeck.Solid(102);
        chart.Series[0].Format.Fill = ChartTestDeck.Solid(104);

        // Every step draws a square whose red is the number of the step.
        ScenePage page = deck.Build(chart, input => WithFamilies(input, new FakeFamily(draw: static (scene, step) =>
            scene.Paint(ChartAreaLayout.GetOutline(new ChartRect(50, 50, 1, 1)), ChartTestDeck.Filled((byte)step)))));

        ChartTestDeck.AssertItems("100|0|1|101|2|3|4|5|6|7|8|102|104|103|9", Reds(page));
    }

    [TestMethod]
    public void Emit_Groups_AreOrderedByAxisAndKind()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();

        ScenePage page = deck.Build(chart, input =>
        {
            PlottedGroup group = input.Groups[0];
            return input with
            {
                Groups =
                [
                    group with { Kind = ChartGroupKind.Line, Renderer = new FakeFamily(red: 3) },
                    group with { Kind = ChartGroupKind.Area, IsSecondary = true, Renderer = new FakeFamily(red: 4) },
                    group with { Kind = ChartGroupKind.Bar, Renderer = new FakeFamily(red: 2) },
                    group with { Kind = ChartGroupKind.Area, Renderer = new FakeFamily(red: 1) },
                ],
            };
        });

        ChartTestDeck.AssertItems("1|2|3|4", Reds(page));
    }

    [TestMethod]
    [DataRow(false, "1|1|1|2|2|2|2|1|1|1")]

    // A kind that clips itself gets no clip around its series and their lines.
    [DataRow(true, "1|1|1|2|1|1|2|1|1|1")]
    public void Emit_Clips_CoverTheSeriesOnlyAndAreClosed(bool clipsItself, string expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        _ = chart.SetTitle("T");
        ScenePage page = deck.Build(chart, input => WithFamilies(input, new FakeFamily(draw: static (scene, step) =>
            scene.Paint(ChartAreaLayout.GetOutline(new ChartRect(50, 50, 1, 1)), ChartTestDeck.Filled((byte)step)), clipsItself: clipsItself)));

        // The number of clips around every step: that of the chart, and that of the plot area around gridlines, series, lines and analysis.
        var depths = new List<int>();
        int depth = 0;
        foreach (Graphics.Commands.Command command in page.DisplayList.Commands)
        {
            depth += command.Opcode switch { Graphics.Commands.Opcode.PushClip => 1, Graphics.Commands.Opcode.PopClip => -1, _ => 0 };
            if (command.Opcode == Graphics.Commands.Opcode.FillPath)
            {
                depths.Add(depth);
            }
        }

        ChartTestDeck.AssertItems(expected, depths);
        Assert.AreEqual(0, depth);
    }

    [TestMethod]
    public void Draw_TurnedFrame_IsUprightAndReported()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(200, 100);
        chart.Format.Fill = ChartTestDeck.Solid(9);
        chart.Frame.DeclaredTransform = chart.Frame.DeclaredTransform! with { Rotation = Primitives.Angle.FromDegrees(90), FlipHorizontal = true };

        ScenePage page = deck.Build();

        ChartTestDeck.AssertItems("fill 100 50 200 100 r9|clip", TableDrawing.List(page));
        deck.Sink.AssertCount("PS1708", 1);
        Primitives.Geometry.RectangleF bounds = page.Metrics.Elements[^1].VisualBounds;
        Assert.AreEqual(100, bounds.X, 0.01);
        Assert.AreEqual(200, bounds.Width, 0.01);
    }

    [TestMethod]
    [DataRow(0.0, 100.0)]
    [DataRow(100.0, 0.0)]
    public void Draw_FrameWithoutArea_DrawsNothing(double width, double height)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(width: width, height: height);
        chart.Format.Fill = ChartTestDeck.Solid(9);

        Assert.IsEmpty(TableDrawing.List(deck.Build()));
        deck.Sink.AssertNone();
    }

    private static ChartRenderInput WithFamilies(ChartRenderInput input, IChartFamilyRenderer renderer)
    {
        return input with { Groups = [.. input.Groups.Select(group => group with { Renderer = renderer })] };
    }

    // The red parts of the colors of the fills.
    private static IEnumerable<int> Reds(ScenePage page)
    {
        return TableDrawing.List(page).Where(static item => item.StartsWith("fill", StringComparison.Ordinal)).Select(static item => int.Parse(item.Split(' ')[5].AsSpan(1), System.Globalization.CultureInfo.InvariantCulture));
    }
}
