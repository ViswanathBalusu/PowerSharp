// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-138")]
[Requirement("FR-CHR-139")]
public sealed class RegionMapFallbackTests
{
    private static Chart Add(ChartTestDeck deck)
    {
        Chart chart = ExtendedTestChart.Add(deck, ChartType.RegionMap, [1, 2], ExtendedTestChart.Level("France,Spain"));
        _ = chart.SetTitle("Sales");
        return chart;
    }

    [TestMethod]
    public void Draw_NoPicture_ShowsTheTitleAndANote()
    {
        using var deck = new ChartTestDeck();
        _ = Add(deck);
        var resolver = new Resolver();

        ScenePage page = deck.Build(new RenderOptions { Resources = resolver });

        string text = string.Join(' ', ChartTestDeck.Texts(page));
        StringAssert.Contains(text, "Sales");
        StringAssert.Contains(text, ChartStrings.Default.MapUnavailable);
        deck.Sink.AssertCodes("PS1706");
        Assert.AreEqual(0, resolver.Count);
    }

    [TestMethod]
    public void Draw_StoredPicture_IsDrawnInPlaceOfTheMap()
    {
        using var deck = new ChartTestDeck();
        Chart chart = Add(deck);
        var resolver = new Resolver();
        int asked = 0;

        ScenePage page = deck.Draw(chart, scene => ChartRenderer.Render(scene.Element, chart, ChartRenderSettings.Default, () => ++asked > 0), new RenderOptions { Resources = resolver });

        Assert.IsEmpty(ChartTestDeck.Texts(page));
        Assert.AreEqual((1, 0), (asked, resolver.Count));
        deck.Sink.AssertCodes("PS1706", "PS1709");
    }

    private sealed class Resolver : IResourceResolver
    {
        public int Count { get; private set; }

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Count++;
            return new ValueTask<ResourceResolution>(new ResourceResolution.UseDefault());
        }
    }
}
