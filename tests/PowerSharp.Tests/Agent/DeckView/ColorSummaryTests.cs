// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.FormattingViews;

/// <summary>Colors in the view (T10.19.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-FMT-007")]
[Requirement("FR-FMT-422")]
public sealed class ColorSummaryTests
{
    [TestMethod]
    public void AThemeColor_HasSlotHexAndAlpha_ALiteralNoSlot()
    {
        Presentation deck = ViewJson.Deck(
            """{ "op": "setFill", "targets": [ "@S" ], "fill": { "theme": "accent1", "alpha": 0.5 } }""",
            """{ "op": "setFill", "targets": [ "@C" ], "fill": "#A0B0C0" }""");

        JsonElement themed = ViewJson.Shape(deck, "S").GetProperty("fill").GetProperty("color");
        Assert.AreEqual("accent1", themed.GetProperty("theme").GetString());
        Assert.MatchesRegex("^#[0-9A-F]{6}$", themed.GetProperty("hex").GetString()!);
        Assert.AreEqual(50, themed.GetProperty("alpha").GetDouble());
        JsonElement literal = ViewJson.Shape(deck, "C").GetProperty("fill").GetProperty("color");
        Assert.AreEqual("#A0B0C0", literal.GetProperty("hex").GetString());
        Assert.IsFalse(literal.TryGetProperty("theme", out _));
        Assert.IsFalse(literal.TryGetProperty("alpha", out _));
    }
}
