// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.FormattingViews;

/// <summary>The formatting fields at the Full level (T10.19.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-421")]
[Requirement("TR-FMT-013")]
public sealed class FormattingFullTests
{
    [TestMethod]
    public void TheSourceLevels_AreListed_ForWhatIsNotABuiltInDefault()
    {
        Presentation deck = ViewJson.Deck("""{ "op": "setLine", "targets": [ "@S" ], "line": { "width": "3pt" } }""");

        JsonElement sources = ViewJson.Shape(deck, "S", DetailLevel.Full).GetProperty("formatSources");

        Assert.AreEqual("shapeStyle", sources.GetProperty("fill").GetString());
        Assert.AreEqual("declared", sources.GetProperty("lineWidth").GetString());
        Assert.IsFalse(sources.TryGetProperty("shape3D", out _));
        Assert.IsFalse(ViewJson.Shape(deck, "S").TryGetProperty("formatSources", out _));
    }

    [TestMethod]
    public void APictureFillOfAShape_ListsItsImageEffects()
    {
        string uri = "data:image/png;base64," + Convert.ToBase64String(Tests.Formatting.PictureFillFittingTests.Png(4, 4));
        Presentation deck = ViewJson.Deck("{ \"op\": \"setFill\", \"targets\": [ \"@S\" ], \"fill\": { \"type\": \"picture\", \"transparency\": 0.5, \"image\": \"" + uri + "\" } }");

        JsonElement shape = ViewJson.Shape(deck, "S", DetailLevel.Full);

        Assert.AreEqual("alphaModulateFixedEffect", shape.GetProperty("fillImageEffects")[0].GetString());
        StringAssert.StartsWith(shape.GetProperty("fill").GetProperty("picture").GetProperty("image").GetString(), "image:", StringComparison.Ordinal);
    }
}
