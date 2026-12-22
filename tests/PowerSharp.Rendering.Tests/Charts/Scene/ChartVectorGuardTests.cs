// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

[TestClass]
public sealed class ChartVectorGuardTests
{
    // One chart of every kind goes through the whole renderer; a kind that is implemented later is checked here from then on.
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Find_EveryKind_IsDrawnAsShapesAndText(ChartGroupKind kind, ExtendedChartLayout layout)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(kind: kind == ChartGroupKind.Extended ? ChartKind.Extended : ChartKind.Classic);
        ChartGroup group = ChartTestDeck.AddGroup(chart, NewGroup(kind, layout));
        _ = ChartTestDeck.AddSeries(group, 0, "A", 3, 1, 2);
        _ = chart.SetTitle("Title");
        _ = chart.ShowLegend();

        ScenePage page = deck.Build();

        Assert.IsNull(ChartVectorGuard.Find(page.DisplayList, Rule(page, false)));
        CollectionAssert.Contains(ChartTestDeck.Texts(page), "Title");
    }

    public static IEnumerable<object[]> Kinds
    {
        get
        {
            foreach (ChartGroupKind kind in Enum.GetValues<ChartGroupKind>().Where(static kind => kind != ChartGroupKind.Extended))
            {
                yield return [kind, default(ExtendedChartLayout)];
            }

            foreach (ExtendedChartLayout layout in Enum.GetValues<ExtendedChartLayout>())
            {
                yield return [ChartGroupKind.Extended, layout];
            }
        }
    }

    [TestMethod]
    public void Find_RasterizedBand_IsAViolation()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ScenePage page = deck.Draw(chart, static scene =>
        {
            Graphics.Building.DisplayListBuilder builder = scene.Element.Builder;
            builder.DrawImage(builder.AddImage(NewImage()), scene.ToPage, new RectangleF(0, 0, 1, 1));
        });

        StringAssert.Contains(ChartVectorGuard.Find(page.DisplayList, Rule(page, allowsImages: false)), "image");
        Assert.IsNull(ChartVectorGuard.Find(page.DisplayList, Rule(page, allowsImages: true)));
    }

    [TestMethod]
    public void Find_ImageInASubList_IsAViolation()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ScenePage page = deck.Draw(chart, static scene =>
        {
            Graphics.Building.DisplayListBuilder builder = scene.Element.Builder;
            Graphics.Building.DisplayListBuilder list = builder.BeginSubList();
            list.DrawImage(list.AddImage(NewImage()), scene.ToPage, new RectangleF(0, 0, 1, 1));
            builder.DrawList(list.EndSubList());
        });

        Assert.IsNotNull(ChartVectorGuard.Find(page.DisplayList, Rule(page, allowsImages: false)));
    }

    [TestMethod]
    public void Find_EffectsThatNobodyDeclares_AreAViolation()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.Format.Fill = ChartTestDeck.Solid(1);
        chart.Format.Effects = Formatting.EffectList.Empty with { SoftEdge = new Formatting.SoftEdge(Primitives.Length.FromPoints(3)) };
        DisplayList list = deck.Build().DisplayList;
        string reference = list.Elements.Entries[^1].Ref;

        StringAssert.Contains(ChartVectorGuard.Find(list, new ChartVectorRule(reference, false, AllowsEffects: false)), "effects");
        Assert.IsNull(ChartVectorGuard.Find(list, new ChartVectorRule(reference, false, AllowsEffects: true)));
    }

    private static ImageResource NewImage()
    {
        return ImageResource.CreateRaster(new BlobId([.. Enumerable.Range(1, 32).Select(static i => (byte)i)]), ImageFormat.Png, new Size2I(1, 1));
    }

    private static ChartVectorRule Rule(ScenePage page, bool allowsImages)
    {
        return new ChartVectorRule(page.DisplayList.Elements.Entries[^1].Ref, allowsImages, AllowsEffects: false);
    }

    private static ChartGroup NewGroup(ChartGroupKind kind, ExtendedChartLayout layout)
    {
        return kind switch
        {
            ChartGroupKind.Bar or ChartGroupKind.Bar3D => new BarChartGroup(kind == ChartGroupKind.Bar3D),
            ChartGroupKind.Line or ChartGroupKind.Line3D => new LineChartGroup(kind == ChartGroupKind.Line3D),
            ChartGroupKind.Area or ChartGroupKind.Area3D => new AreaChartGroup(kind == ChartGroupKind.Area3D),
            ChartGroupKind.Pie or ChartGroupKind.Pie3D => new PieChartGroup(kind == ChartGroupKind.Pie3D),
            ChartGroupKind.Doughnut => new DoughnutChartGroup(),
            ChartGroupKind.OfPie => new OfPieChartGroup(),
            ChartGroupKind.Radar => new RadarChartGroup(),
            ChartGroupKind.Scatter => new ScatterChartGroup(),
            ChartGroupKind.Stock => new StockChartGroup(),
            ChartGroupKind.Surface or ChartGroupKind.Surface3D => new SurfaceChartGroup(kind == ChartGroupKind.Surface3D),
            ChartGroupKind.Bubble => new BubbleChartGroup(),
            _ => new ExtendedChartGroup(layout),
        };
    }
}
