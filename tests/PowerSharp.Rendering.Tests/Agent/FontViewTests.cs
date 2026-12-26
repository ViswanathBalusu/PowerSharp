// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>The font fields of DeckView (T12.19.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-450")]
public sealed class FontViewTests
{
    [TestMethod]
    public void SubstitutedFont_IsNamedWithItsRuns()
    {
        using var deck = new FontLintDeck();
        TextBody body = deck.Box("text", "Nowhere Sans");

        JsonElement change = Members(deck, DetailLevel.Style, "fontChanges").Single()[0];

        Assert.AreEqual(
            $$"""{"font":"Nowhere Sans","fontUsed":"Main Font","substituted":true,"refs":["{{ElementRef.Of(body.Paragraphs[0].Items[0])}}"]}""",
            change.GetRawText());
    }

    [TestMethod]
    [DataRow(true, false, "bold")]
    [DataRow(false, true, "italic")]
    [DataRow(true, true, "boldItalic")]
    public void SynthesizedStyle_IsTold(bool bold, bool italic, string expected)
    {
        using var deck = new FontLintDeck();
        RunProperties properties = deck.Box("text").Paragraphs[0].Runs.First().Properties;
        properties.Bold = bold;
        properties.Italic = italic;

        JsonElement change = Members(deck, DetailLevel.Style, "fontChanges").Single()[0];

        Assert.AreEqual(expected, change.GetProperty("synthetic").GetString());
        Assert.IsFalse(change.TryGetProperty("substituted", out _));
    }

    [TestMethod]
    public void FontThatIsThere_IsNotNews()
    {
        using var deck = new FontLintDeck();
        _ = deck.Box("text");

        Assert.IsEmpty(Members(deck, DetailLevel.Full, "fontChanges"));
        Assert.IsEmpty(Members(deck, DetailLevel.Full, "missingGlyphs"));
    }

    [TestMethod]
    public void DeckFonts_AreUsedEmbeddedAndMissing()
    {
        using var deck = new FontLintDeck();
        _ = deck.Box("four");
        _ = deck.Box("three", "Nowhere Sans");
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(FontLintDeck.Main), FontEmbeddingScope.AllCharacters);

        // The theme of a master has a member with this name too.
        JsonElement fonts = Members(deck, DetailLevel.Style, "fonts").Single(static member => member.TryGetProperty("used", out _));

        Assert.IsTrue(fonts.GetProperty("used").EnumerateArray().Any(static font => font.GetRawText() == """{"font":"Nowhere Sans","slots":["latin"],"characters":5}"""), fonts.GetRawText());
        JsonElement embedded = fonts.GetProperty("embedded").EnumerateArray().Single();
        Assert.AreEqual("Main Font", embedded.GetProperty("font").GetString());
        Assert.AreEqual("""["regular"]""", embedded.GetProperty("styles").GetRawText());
        string?[] missing = [.. fonts.GetProperty("missing").EnumerateArray().Select(static font => font.GetString())];
        CollectionAssert.Contains(missing, "Nowhere Sans");
        CollectionAssert.DoesNotContain(missing, FontLintDeck.Main);
        Assert.IsEmpty(Members(deck, DetailLevel.Layout, "fonts"));
    }

    [TestMethod]
    public void FullDetail_HasLinesAndMissingGlyphs()
    {
        using var deck = new FontLintDeck();
        _ = deck.Box("aaaaaaaaaaaaaaa bbbbbbbbbbbbbbb\n\u4E2Dc\u4E2D");

        Assert.AreEqual(
            """[{"paragraph":0,"lines":2,"ranges":[[0,16],[16,31]]},{"paragraph":1,"lines":1,"ranges":[[0,3]]}]""",
            Members(deck, DetailLevel.Full, "textLines").Single().GetRawText());
        JsonElement missing = Members(deck, DetailLevel.Full, "missingGlyphs").Single()[0];
        Assert.AreEqual(("U+4E2D", 2), (missing.GetProperty("character").GetString(), missing.GetProperty("count").GetInt32()));
        Assert.IsEmpty(Members(deck, DetailLevel.Style, "textLines"));
    }

    private static List<JsonElement> Members(FontLintDeck deck, DetailLevel detail, string name)
    {
        return FontLintDeck.Members(deck.Presentation.Describe(new DescribeOptions(detail) { Contributors = RenderingDeckView.CreateContributors(deck.Fonts) }).ToJson(), name);
    }
}
