// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Tables;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

[TestClass]
public sealed class ChartTaggingTests
{
    private static readonly RenderOptions s_tagged = new() { Structure = StructureMode.Tagged };

    [TestMethod]
    public void Draw_TaggedPage_HasOneFigureWithTheAlternativeText()
    {
        using var deck = new ChartTestDeck();
        Chart chart = NewFullChart(deck);
        chart.Frame.AltText = "Sales rise";

        ScenePage page = deck.Build(s_tagged);

        StructureTag[] tags = Tags(page);
        // The table of the data, which nobody sees, follows the figure.
        ChartTestDeck.AssertItems("Sect|Figure|Table", tags.Select(static tag => tag.Role).Take(3));
        Assert.AreEqual(1, tags.Count(static tag => tag.Role == StructureRole.Figure));
        Assert.AreEqual("Sales rise", tags[1].AlternateText);
        Assert.AreEqual(Count(page, Opcode.BeginTag), Count(page, Opcode.EndTag));
        Assert.AreEqual(Count(page, Opcode.BeginArtifact), Count(page, Opcode.EndArtifact));
        Assert.IsNotEmpty(ChartTestDeck.Texts(page));
    }

    [TestMethod]
    public void Draw_DecorativeChart_IsAnArtifact()
    {
        using var deck = new ChartTestDeck();
        NewFullChart(deck).Frame.IsDecorative = true;

        ScenePage page = deck.Build(s_tagged);

        ChartTestDeck.AssertItems("Sect", Tags(page).Select(static tag => tag.Role));

        // The other one is the background of the page.
        Assert.AreEqual(2, Count(page, Opcode.BeginArtifact));
    }

    [TestMethod]
    public void Draw_ClickAction_IsOneRegionOverTheFrame()
    {
        using var deck = new ChartTestDeck();
        Chart chart = NewFullChart(deck);
        chart.Frame.ClickAction = Hyperlink.ToUrl("https://example.org/");

        ScenePage page = deck.Build(new RenderOptions { EmitLinks = true });

        Command link = page.DisplayList.Commands.ToArray().Single(static command => command.Opcode == Opcode.Link);
        RectangleF region = page.DisplayList.Resources.Paths[link.AsLink().Region].Bounds;
        Assert.AreEqual(500, region.Width, 0.01);
        Assert.AreEqual(300, region.Height, 0.01);
    }

    [TestMethod]
    public void Draw_DeletedElements_DrawNothing()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2, points: 0);
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.IsDeleted = true;
        }

        Legend legend = chart.ShowLegend();
        legend.HideEntry(0);
        legend.HideEntry(1);

        ScenePage page = deck.Build();

        Assert.IsEmpty(ChartTestDeck.Texts(page));
        Assert.AreEqual(0, TableDrawing.List(page).Count(static item => item != "clip"));
    }

    [TestMethod]
    public void Draw_HiddenSeries_IsNotInTheLegend()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        chart.PlotArea.Groups[0].Series[0].SetIsFiltered(true);
        _ = chart.ShowLegend();
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.IsDeleted = true;
        }

        ChartTestDeck.AssertItems("S2", ChartTestDeck.Texts(deck.Build()));
    }

    private static Chart NewFullChart(ChartTestDeck deck)
    {
        Chart chart = deck.AddColumns(series: 2);
        _ = chart.SetTitle("Title");
        _ = chart.ShowLegend();
        _ = chart.PlotArea.ShowDataTable();
        return chart;
    }

    private static StructureTag[] Tags(ScenePage page)
    {
        return [.. page.DisplayList.Commands.ToArray().Where(static command => command.Opcode == Opcode.BeginTag).Select(command => (StructureTag)page.DisplayList.Resources.Tags[command.AsBeginTag().Tag])];
    }

    private static int Count(ScenePage page, Opcode opcode)
    {
        return page.DisplayList.Commands.ToArray().Count(command => command.Opcode == opcode);
    }
}
