// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Fonts;

/// <summary>Substitutions, the bytes of fonts and smaller embedded fonts (T12.17.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontManagementTests
{
    private const string Family = "Managed";

    [TestMethod]
    [Requirement("FR-LYT-397")]
    [Requirement("FR-LYT-073")]
    public void Substitutions_HaveTheirRefs()
    {
        using var deck = new FitTestDeck();
        TextBody missing = deck.AddTextBox("ab");
        EmbeddingTestFont.SetFont(missing, "No Such Font");
        _ = deck.AddTextBox("cd");

        FontSubstitutionUse[] uses = [.. deck.Presentation.GetSubstitutions(deck.Fonts, [deck.Slide]).Where(static u => u.Info.RequestedTypeface == "No Such Font")];

        CollectionAssert.AreEquivalent(new[] { SubstitutionReason.Missing, SubstitutionReason.Fallback }, uses.Select(static u => u.Info.Reason).ToArray());
        foreach (FontSubstitutionUse use in uses)
        {
            CollectionAssert.AreEqual(new[] { ElementRef.Of(missing.Paragraphs[0].Items[0]) }, use.Refs.ToArray());
        }
        Assert.IsEmpty(deck.Presentation.GetSubstitutions(deck.Fonts, []));
    }

    [TestMethod]
    [Requirement("FR-LYT-398")]
    public void FontBytes_AreThoseThatLayoutUses()
    {
        using var deck = new FitTestDeck();
        byte[] installed = EmbeddingTestFont.Create(Family);
        using FontProvider provider = EmbeddingTestFont.CreateProvider(installed);

        CollectionAssert.AreEqual(installed, deck.Presentation.GetFontBytes(Family, provider: provider).ToArray());
        Assert.IsTrue(deck.Presentation.GetFontBytes("No Such Font", provider: provider).IsEmpty);

        byte[] embedded = EmbeddingTestFont.Create(Family, 1000);
        deck.Presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont(Family), EmbeddingTestFont.Store(deck.Presentation, embedded)));
        CollectionAssert.AreEqual(embedded, deck.Presentation.GetFontBytes(Family, provider: provider).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-400")]
    public void Compress_LeavesTheUsedCharacters()
    {
        using var deck = new FitTestDeck();
        EmbeddingTestFont.SetFont(deck.AddTextBox("ab"), Family);
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family), FontEmbeddingScope.AllCharacters);
        byte[] whole = EmbeddingTestFont.Save(deck.Presentation);

        // A whole font that was read is its own original.
        using var again = Presentation.Load(new MemoryStream(whole));
        Assert.AreEqual(1, again.CompressEmbeddedFonts());
        byte[] small = EmbeddingTestFont.Save(again);
        Assert.AreEqual("ab", EmbeddingTestFont.GetCharacters(EmbeddingTestFont.GetParts(small).Single().Value));
        Assert.AreEqual(0, again.CompressEmbeddedFonts());

        // The rest of a subset that was read is not known.
        using var subset = Presentation.Load(new MemoryStream(small));
        var sink = new RecordingDiagnosticsSink();
        Assert.AreEqual(0, subset.CompressEmbeddedFonts(sink));
        Assert.AreEqual("PS1217", sink.Diagnostics.Single().Code.ToString());
    }
}
