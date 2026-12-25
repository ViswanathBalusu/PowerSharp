// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Binding;
using PowerSharp.Charts;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Binding;

/// <summary>The limits of what a binding generates (T40.09.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-400")]
[Requirement("FR-ENH-047")]
public sealed class BindingLimitTests
{
    private const string Data = """{ "items": [ { "sub": [ 1, 2 ] }, { "sub": [ 3, 4 ] }, { "sub": [ 5, 6 ] } ] }""";

    private static void Exceeds(Presentation deck, EnhancementLimits limits, string name, Shape shape)
    {
        OpError error = BindingDecks.Fail(deck, Data, new BindOptions { Limits = limits }).Single();

        Assert.AreEqual("PSA4002", error.Code);
        Assert.Contains(name, error.Message);
        Assert.AreEqual(ElementRef.Of(shape).ToString(), error.Target);
    }

    [TestMethod]
    [DataRow("{{#each items}}\n{{#each sub}}\nx\n{{/each}}\n{{/each}}", 6)]
    [DataRow("{{#each items}}{{#each sub}}x{{/each}}{{/each}}", 9)]
    public void GeneratedParagraphs(string text, int needed)
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, text.Split('\n'));

        Exceeds(deck, new EnhancementLimits { MaxGeneratedParagraphs = needed - 1 }, "MaxGeneratedParagraphs", box);
        _ = BindingDecks.Bind(deck, Data, new BindOptions { Limits = new EnhancementLimits { MaxGeneratedParagraphs = needed } });
    }

    [TestMethod]
    public void GeneratedParagraphsOfRows()
    {
        using Presentation deck = BindingDecks.Create();
        Table table = deck.Slides[0].Shapes.Shapes.AddTable(1, 2, BindingDecks.Box);
        table.SetText(0, 0, "{{#each items}}a");
        table.SetText(0, 1, "b{{/each}}");

        Exceeds(deck, new EnhancementLimits { MaxGeneratedParagraphs = 5 }, "MaxGeneratedParagraphs", table);
        _ = BindingDecks.Bind(deck, Data, new BindOptions { Limits = new EnhancementLimits { MaxGeneratedParagraphs = 6 } });
        Assert.HasCount(3, table.Rows);
    }

    [TestMethod]
    public void GeneratedSlides()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape marker = BindingDecks.AddMarker(deck.Slides[0], "bind:each=items");

        Exceeds(deck, new EnhancementLimits { MaxGeneratedSlides = 2 }, "MaxGeneratedSlides", marker);
        _ = BindingDecks.Bind(deck, Data, new BindOptions { Limits = new EnhancementLimits { MaxGeneratedSlides = 3 } });
        Assert.HasCount(3, deck.Slides);
    }

    [TestMethod]
    public void NestedBlocks()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "{{#each items}}{{#each sub}}{{#if @first}}x{{/if}}{{/each}}{{/each}}");

        Exceeds(deck, new EnhancementLimits { MaxBindingNestingDepth = 2 }, "MaxBindingNestingDepth", box);
        _ = BindingDecks.Bind(deck, Data, new BindOptions { Limits = new EnhancementLimits { MaxBindingNestingDepth = 3 } });
        Assert.AreEqual("xxx", BindingDecks.TextOf(box));
    }

    [TestMethod]
    public void ARepeatedSlide_IsAnOpenBlock()
    {
        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddMarker(deck.Slides[0], "bind:each=items");
        AutoShape box = BindingDecks.AddText(deck, "{{#each sub}}x{{/each}}");

        Exceeds(deck, new EnhancementLimits { MaxBindingNestingDepth = 1 }, "MaxBindingNestingDepth", box);
    }

    [TestMethod]
    public void TheStandardLimits_AreThoseOfTheSpecification()
    {
        EnhancementLimits limits = BindOptions.Default.Limits;
        Assert.AreEqual((10_000, 1_000, 16), (limits.MaxGeneratedParagraphs, limits.MaxGeneratedSlides, limits.MaxBindingNestingDepth));

        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "{{#each items}}", "x", "{{/each}}");
        OpError error = BindingDecks.Fail(deck, "{ \"items\": [" + string.Join(',', Enumerable.Repeat("1", 10_001)) + "] }").Single();
        Assert.AreEqual("PSA4002 " + ElementRef.Of(box), error.Code + " " + error.Target);
    }

    // Many tags for one long value stay below the limit of paragraphs.
    [TestMethod]
    [Requirement("FR-ENH-047")]
    public void InsertedText()
    {
        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddText(deck, "{{#each items}}{{../long}}{{/each}}");

        OpError error = BindingDecks.Fail(deck, "{ \"long\": \"" + new string('x', 1 << 20) + "\", \"items\": [" + string.Join(',', Enumerable.Repeat("1", 65)) + "] }").Single();

        Assert.AreEqual("PSA4002", error.Code);
        Assert.Contains("MaxInsertedCharacters", error.Message);
    }

    [TestMethod]
    [Requirement("FR-ENH-045")]
    public void ChartsOfAllSlides()
    {
        // Two categories and two series on each of three slides, although one value is all that the data holds.
        const string Json = """{ "items": [1, 2, 3], "sales": { "categories": ["a", "b"], "series": [ { "values": [1] }, { "values": [] } ] } }""";
        Chart chart = DataCharts.Small();
        using Presentation deck = chart.Presentation!;
        Shape frame = deck.Slides[0].Shapes.Shapes.Single();
        frame.Name = "bind:sales";
        _ = BindingDecks.AddMarker(deck.Slides[0], "bind:each=items");

        OpError points = BindingDecks.Fail(deck, Json, Charts(new ResourceLimits { MaxChartDataPoints = 11 })).Single();
        OpError series = BindingDecks.Fail(deck, Json, Charts(new ResourceLimits { MaxChartSeries = 1 })).Single();

        Assert.AreEqual("PSA4002", points.Code);
        Assert.Contains("MaxChartDataPoints of 11: at least 12", points.Message);
        Assert.AreEqual("PSA4002", series.Code);
        Assert.Contains("MaxChartSeries of 1: at least 2", series.Message);
        _ = BindingDecks.Bind(deck, Json, Charts(new ResourceLimits { MaxChartDataPoints = 12, MaxChartSeries = 2 }));
        Assert.HasCount(3, deck.Slides);

        static BindOptions Charts(ResourceLimits limits)
        {
            return new BindOptions { Limits = new EnhancementLimits { Resources = limits } };
        }
    }

    // The JSON is small, but the table would have 400 million cells.
    [TestMethod]
    [Requirement("FR-ENH-045")]
    public void AWideAndLongEmptyChart_IsRefusedBeforeItsTableIsMade()
    {
        Chart chart = DataCharts.Small();
        using Presentation deck = chart.Presentation!;
        deck.Slides[0].Shapes.Shapes.Single().Name = "bind:sales";
        JsonElement data = BindingDecks.Json(
            "{ \"sales\": { \"categories\": [" + string.Join(',', Enumerable.Repeat("null", 400_000)) + "], \"series\": [" + string.Join(',', Enumerable.Repeat("{\"values\":[]}", 1_000)) + "] } }");

        long before = GC.GetAllocatedBytesForCurrentThread();
        BindingException exception = Assert.ThrowsExactly<BindingException>(() => deck.Bind(data, new BindOptions { InPlace = true }));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual("PSA4002", exception.Errors.Single().Code);
        Assert.Contains("MaxChartDataPoints", exception.Message);
        Assert.IsLessThan(64L * 1024 * 1024, allocated);
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
    }

    [TestMethod]
    public void ACancelledBinding_LeavesTheDeck()
    {
        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddText(deck, "{{#each items}}x{{/each}}");
        byte[] before = BindingDecks.Save(deck);

        _ = Assert.Throws<OperationCanceledException>(() => deck.Bind(BindingDecks.Json(Data), new BindOptions { InPlace = true }, new CancellationToken(canceled: true)));

        CollectionAssert.AreEqual(before, BindingDecks.Save(deck));
    }
}
