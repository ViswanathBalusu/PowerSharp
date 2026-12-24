// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Embedding;

namespace PowerSharp.Rendering.Tests.Fonts;

/// <summary>Embedded fonts at save (T12.17.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontEmbeddingServiceTests
{
    private const string Family = "Kept Current";
    private const string Part = "ppt/fonts/font1.fntdata";

    [TestMethod]
    [Requirement("FR-LYT-394")]
    [Requirement("SR-LYT-006")]
    [Requirement("SR-LYT-008")]
    public void TextThatChangesAfterwards_IsInTheSavedSubset()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("ab");
        EmbeddingTestFont.SetFont(body, Family);
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family), FontEmbeddingScope.UsedCharacters);
        body.Paragraphs[0].Items.OfType<Run>().Single().Text = "bxyz(";

        byte[] eot = EmbeddingTestFont.GetParts(EmbeddingTestFont.Save(deck.Presentation))[Part];

        Assert.AreEqual("()bxyz", EmbeddingTestFont.GetCharacters(eot));
        EotFont header = EotCodec.Decode(eot);
        Assert.AreEqual((0x00020001u, EotAttributes.Subset, Family), (header.Version, header.Flags, header.FamilyName));
    }

    [TestMethod]
    [Requirement("FR-PPT-337")]
    public void FontFileOfAnotherFormat_BecomesEotForAPptFile()
    {
        using var deck = new FitTestDeck();
        byte[] file = EmbeddingTestFont.Create(Family);
        var font = new EmbeddedFont(new TextFont(Family), deck.Presentation.Blobs.Get(deck.Presentation.Blobs.Add(file)));
        deck.Presentation.Fonts.AttachEmbeddedFont(font);

        byte[]?[]? data = ((IFontEmbedder)RenderingLayoutServices.Default.FontEmbedding!).EncodeAsEot(deck.Presentation, font);

        EotFont eot = EotCodec.Decode(data![0]);
        Assert.AreEqual((Family, false), (eot.FamilyName, eot.IsSubset));
        Assert.IsTrue(data is [_, null, null, null]);
    }

    [TestMethod]
    [Requirement("FR-LYT-394")]
    public void ScopeOfTheDeck_DecidesAtSave()
    {
        using var deck = new FitTestDeck();
        EmbeddingTestFont.SetFont(deck.AddTextBox("ab"), Family);
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family), FontEmbeddingScope.UsedCharacters);
        deck.Presentation.Fonts.EmbedScope = FontEmbeddingScope.AllCharacters;

        byte[] eot = EmbeddingTestFont.GetParts(EmbeddingTestFont.Save(deck.Presentation))[Part];

        Assert.IsFalse(EotCodec.Decode(eot).IsSubset);
        Assert.HasCount(94, EmbeddingTestFont.GetCharacters(eot));
    }

    [TestMethod]
    [Requirement("FR-LYT-394")]
    public void SubsetWithoutTheWholeFont_StaysAndIsReported()
    {
        using var deck = new FitTestDeck();
        EmbeddingTestFont.SetFont(deck.AddTextBox("ab"), Family);
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family), FontEmbeddingScope.UsedCharacters);
        byte[] file = EmbeddingTestFont.Save(deck.Presentation);
        using var again = Presentation.Load(new MemoryStream(file));

        var unchanged = new RecordingDiagnosticsSink();
        CollectionAssert.AreEqual(EmbeddingTestFont.GetParts(file)[Part], EmbeddingTestFont.GetParts(EmbeddingTestFont.Save(again, unchanged))[Part]);
        Assert.IsFalse(unchanged.Diagnostics.Any(static d => d.Code.ToString() == "PS1217"));

        again.Slides[0].Shapes.Shapes.OfType<Shapes.AutoShape>().Single().TextBody!.Paragraphs[0].Items.OfType<Run>().Single().Text = "abc";
        var changed = new RecordingDiagnosticsSink();
        CollectionAssert.AreEqual(EmbeddingTestFont.GetParts(file)[Part], EmbeddingTestFont.GetParts(EmbeddingTestFont.Save(again, changed))[Part]);
        Assert.AreEqual(1, changed.Diagnostics.Count(static d => d.Code.ToString() == "PS1217"));
    }

    [TestMethod]
    [Requirement("FR-LYT-394")]
    public void WithoutTheService_NewFontsAreRefusedAndReadOnesKept()
    {
        using var deck = new FitTestDeck();
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family), FontEmbeddingScope.AllCharacters);

        FeatureNotSupportedException e = Assert.ThrowsExactly<FeatureNotSupportedException>(() => EmbeddingTestFont.Save(deck.Presentation, layout: LayoutServices.None));
        Assert.Contains("PowerSharp.Rendering", e.Message);

        byte[] file = EmbeddingTestFont.Save(deck.Presentation);
        using var again = Presentation.Load(new MemoryStream(file));
        CollectionAssert.AreEqual(EmbeddingTestFont.GetParts(file)[Part], EmbeddingTestFont.GetParts(EmbeddingTestFont.Save(again, layout: LayoutServices.None))[Part]);
    }

    [TestMethod]
    [Requirement("SR-LYT-016")]
    public void Saves_AreTheSame()
    {
        using var deck = new FitTestDeck();
        EmbeddingTestFont.SetFont(deck.AddTextBox("ab"), Family);
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family), FontEmbeddingScope.UsedCharacters);
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family, bold: true), FontEmbeddingScope.UsedCharacters);

        SortedDictionary<string, byte[]> first = EmbeddingTestFont.GetParts(EmbeddingTestFont.Save(deck.Presentation));
        SortedDictionary<string, byte[]> second = EmbeddingTestFont.GetParts(EmbeddingTestFont.Save(deck.Presentation));

        CollectionAssert.AreEqual(new[] { Part, "ppt/fonts/font2.fntdata" }, first.Keys.ToArray());
        CollectionAssert.AreEqual(first[Part], second[Part]);
    }
}
