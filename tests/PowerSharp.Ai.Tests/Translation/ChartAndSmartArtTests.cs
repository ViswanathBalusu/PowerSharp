// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Translation;

/// <summary>The texts of charts and SmartArt in a translation (FR-AIS-040, T39.11.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-040")]
public sealed class ChartAndSmartArtTests
{
    private static readonly Rect2D s_bounds = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));

    private static readonly string[] s_series = ["NORTH", "SOUTH"];
    private static readonly string[] s_categories = ["SPRING", "SUMMER"];
    private static readonly string[] s_nodes = ["PLAN", "BUILD"];

    [TestMethod]
    [DataRow("fr-FR")]
    [DataRow("ar-SA")]
    public async Task Translate_ChartAndSmartArt_TranslatesTheirTexts(string language)
    {
        using Presentation deck = Deck();

        using ScriptedChatClient client = FakeModel.Translator(static text => text.ToUpperInvariant());
        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, language, new TranslateOptions { Client = client });

        using var saved = new MemoryStream();
        result.Presentation.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var loaded = Presentation.Load(saved);
        Chart chart = loaded.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
        Assert.AreEqual("SALES BY REGION", chart.Title!.GetEffectiveText());
        CollectionAssert.AreEqual(s_series, chart.Series.Select(static series => series.GetEffectiveName()).ToArray());
        CollectionAssert.AreEqual(s_categories, Enumerable.Range(0, chart.Data.Categories.Count).Select(i => chart.Data.Categories[i].Value.Text).ToArray());
        SmartArtDiagram diagram = loaded.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;
        CollectionAssert.AreEqual(s_nodes, diagram.GetAllNodes().Select(static node => node.Text.GetPlainText()).ToArray());
        Assert.IsEmpty(result.NotTranslated);
    }

    [TestMethod]
    public async Task Translate_WorkbookOfTheChart_HasTheTranslationsToo()
    {
        using Presentation deck = Deck();

        using ScriptedChatClient client = FakeModel.Translator(static text => text.ToUpperInvariant());
        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, "fr-FR", new TranslateOptions { Client = client });

        Chart chart = result.Presentation.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single().Chart;

        // The caches are written from the workbook again; they keep the translation only when the cells have it.
        _ = chart.Data.Refresh();
        Assert.AreEqual("NORTH", chart.Series[0].GetEffectiveName());
        Assert.AreEqual("SPRING", chart.Data.Categories[0].Value.Text);
    }

    [TestMethod]
    public async Task Translate_UnchangedTexts_Succeeds()
    {
        using Presentation deck = Deck();

        using ScriptedChatClient client = FakeModel.Translator(static text => text);
        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client });

        Assert.AreEqual("Sales by region", result.Presentation.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single().Chart.Title!.GetEffectiveText());
    }

    private static Presentation Deck()
    {
        Presentation deck = FakeModel.Deck();
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        shapes.Clear();
        Chart chart = shapes.AddChart(ChartType.ClusteredColumn, s_bounds).Chart;
        _ = chart.Data.Bind(ChartDataBinding.FromCsv("Season,North,South\r\nSpring,1,2\r\nSummer,3,4", new CsvBindingOptions { RemoveExtraSeries = true }));
        _ = chart.SetTitle("Sales by region");
        SmartArtDiagram diagram = shapes.AddSmartArt(s_bounds).Diagram;
        foreach (SmartArtNode node in diagram.Nodes.ToArray())
        {
            node.Remove();
        }

        _ = diagram.AddNode("Plan");
        _ = diagram.AddNode("Build");
        return deck;
    }
}
