// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Charts;

[TestClass]
public sealed class ChartRendererIntegrationTests
{
    [TestMethod]
    public void Draw_ChartInAGroup_IsAtItsPlaceOnThePage()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(200, 100);
        chart.Format.Fill = ChartTestDeck.Solid(9);
        AutoShape other = TestSceneEnvironment.AddBox(deck.Slide.Shapes.Shapes, "other", 400, 300);
        GroupShape group = deck.Slide.Shapes.Group([chart.Frame, other]);

        // The group moves by (20, 30) pt and is half as large: the chart starts at its corner.
        DeclaredGroupTransform own = group.Transform!;
        group.Transform = own with
        {
            Offset = new Primitives.Geometry.Point2D(Primitives.Length.FromPoints(120), Primitives.Length.FromPoints(80)),
            Extent = new Primitives.Geometry.Size2D(own.Extent!.Value.Width / 2, own.Extent.Value.Height / 2),
        };

        ScenePage page = deck.Build();

        Assert.Contains("fill 120 80 100 50 r9", TableDrawing.List(page));
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void Draw_ChartOfTheMaster_IsOnTheSlide()
    {
        using var deck = new ChartTestDeck();
        ChartFrame frame = ChartTestDeck.NewFrame(200, 100);
        deck.Slide.Layout!.Master!.Shapes.Shapes.Add(frame);
        frame.Chart.Format.Fill = ChartTestDeck.Solid(9);
        _ = frame.Chart.SetTitle("On the master");

        ScenePage page = deck.Build();
        string text = TestSceneEnvironment.Text(page);

        StringAssert.Contains(text, "On the master");
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void Draw_Cancelled_Throws()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns();
        using var source = new CancellationTokenSource();

        _ = Assert.Throws<OperationCanceledException>(() => deck.Build(new CancellingPart(source), ct: source.Token));
    }

    // A kind without a renderer shows the frame of the chart, never an empty place, and one report.
    [TestMethod]
    public void Draw_KindThatCannotBeDrawn_ShowsTheFrame()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new SurfaceChartGroup(is3D: true)), 0, "Series", 1, 2, 3);
        Assert.IsFalse(ChartFamilyTable.Find(ChartGroupKind.Surface3D)!.IsAvailable, "Use a kind that has no renderer yet, or remove this test with the last one.");
        _ = chart.SetTitle("Title");
        _ = chart.ShowLegend();

        ChartTestDeck.AssertItems("Title", ChartTestDeck.Texts(deck.Build()));
        deck.Sink.AssertCount(1);
        deck.Sink.AssertArgument("PS2405", "contributor", "chart");
    }

    [TestMethod]
    public void Draw_UnknownKind_IsReportedAndTheRestIsDrawn()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(kind: ChartKind.Extended);
        _ = ChartTestDeck.AddGroup(chart, new ExtendedChartGroup((ExtendedChartLayout)99));
        _ = chart.SetTitle("Title");

        ChartTestDeck.AssertItems("Title", ChartTestDeck.Texts(deck.Build()));
        deck.Sink.AssertCodes("PS1705");
    }

    [TestMethod]
    [DataRow(true, "")]
    [DataRow(false, "Title")]
    public void Draw_StoredPicture_IsDrawnInPlaceOfTheChart(bool hasPicture, string texts)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new SurfaceChartGroup(is3D: true)), 0, "Series", 1);
        _ = chart.SetTitle("Title");
        int asked = 0;

        ScenePage page = deck.Draw(chart, scene => ChartRenderer.Render(scene.Element, chart, ChartRenderSettings.Default, () =>
        {
            asked++;
            return hasPicture;
        }));

        ChartTestDeck.AssertItems(texts, ChartTestDeck.Texts(page));
        deck.Sink.AssertCodes(hasPicture ? "PS1709" : "PS2405");
        Assert.AreEqual(1, asked);
    }

    [TestMethod]
    public void Draw_ContributorOfTheSession_ReplacesTheBuiltInDrawing()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = chart.SetTitle("Title");
        var renderer = new FrameScene.Renderer();

        ScenePage page = deck.Build(new RenderOptions { Contributors = SceneContributors.Default with { Charts = renderer } });

        Assert.AreSame(chart.Frame, renderer.Drawn.Single());
        Assert.IsEmpty(ChartTestDeck.Texts(page));
    }

    private sealed class CancellingPart(CancellationTokenSource source) : Rendering.Scene.IElementPart
    {
        public void Emit(Rendering.Scene.ElementContext element)
        {
            source.Cancel();
            new Rendering.Scene.ChartFrameSceneBuilder().Emit(element);
        }
    }
}
