// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>The outline contracts of the deck builder (T38.08.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-070")]
public sealed class DeckOutlineTests
{
    private const string Json =
        """{"title":"Plan","template":"corp","slides":[{"kind":"title","title":"Plan","subtitle":"2027"},{"kind":"twoColumn","left":{"heading":"Now","bullets":[{"text":"a","items":[{"text":"b"}]}]},"right":{"body":"**c**","image":{"source":"logo","altText":"Logo","fit":"contain","focalPoint":{"x":0.25,"y":0.5}}}}],"sections":[{"name":"Data","slides":[{"kind":"chart","chart":{"type":"clusteredColumn","categories":["q1"],"series":[{"name":"s","values":[1.5,null]}]},"table":{"rows":[["h"],["v"]],"headerRow":true},"notes":"n"}]}]}""";

    [TestMethod]
    public void Outline_RoundTripsThroughJson()
    {
        var outline = DeckOutline.FromJson(Json);

        Assert.AreEqual(SlideKind.TwoColumn, outline.Slides[1].Kind);
        Assert.AreEqual("b", outline.Slides[1].Left!.Bullets[0].Items[0].Text);
        Assert.AreEqual(PictureFit.Contain, outline.Slides[1].Right!.Image!.Fit);
        Assert.AreEqual(ChartType.ClusteredColumn, outline.Sections[0].Slides[0].Chart!.Type);
        Assert.IsNull(outline.Sections[0].Slides[0].Chart!.Series[0].Values[1]);

        // Writing and reading again gives the same text.
        string written = outline.ToJson();
        Assert.AreEqual(written, DeckOutline.FromJson(written).ToJson());
        Assert.Contains("\"kind\":\"twoColumn\"", written);
        Assert.Contains("\"focalPoint\":{\"x\":0.25,\"y\":0.5}", written);
    }

    [TestMethod]
    public void MissingListsAreEmptyAndUnknownMembersAreRefused()
    {
        var outline = DeckOutline.FromJson("""{"slides":[{}]}""");

        Assert.IsEmpty(outline.Sections);
        Assert.IsEmpty(outline.Slides[0].Bullets);
        Assert.ThrowsExactly<JsonException>(() => DeckOutline.FromJson("""{"slidez":[]}"""));
        Assert.ThrowsExactly<JsonException>(() => DeckOutline.FromJson("null"));
    }

    [TestMethod]
    public void BuildOptions_HaveTheDocumentedOverflowOrder()
    {
        var options = new BuildOptions();

        CollectionAssert.AreEqual(
            new[] { OverflowStep.Autofit, OverflowStep.Shrink, OverflowStep.Split, OverflowStep.Error },
            new System.Collections.Generic.List<OverflowStep>(options.Overflow.Steps));
    }
}
