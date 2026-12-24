// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Compression;

/// <summary>Embedded fonts keep only the characters that are used (T34.04.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontSubsetStepTests
{
    [TestMethod]
    [Requirement("FR-LOW-066")]
    [Requirement("FR-LOW-068")]
    public void WholeFont_BecomesASubset_AndIsSaved()
    {
        using Presentation deck = WithFont(CompressionDecks.Font("Wide Font"), "Wide Font");

        FontCompressionReport report = PresentationCompressor.SubsetEmbeddedFonts(deck);

        Assert.AreEqual((1, 0), (report.SubsetFonts, report.KeptFonts));
        Assert.IsLessThan(report.BytesBefore, report.BytesAfter);
        using Presentation again = CompressionDecks.Reload(deck);
        Assert.IsTrue(Assert.ContainsSingle(again.Fonts.EmbeddedFonts).IsSubset);
    }

    [TestMethod]
    [Requirement("FR-LOW-066")]
    public void FontThatForbidsSubsets_StaysWhole_WithADiagnostic()
    {
        using Presentation deck = WithFont(CompressionDecks.Font("Whole Font", fsType: 0x100), "Whole Font");
        var sink = new CollectingDiagnosticsSink();

        CompressionReport report = PresentationCompressor.Compress(deck, new CompressionOptions { Diagnostics = sink });

        Assert.AreEqual((0, 1), (report.Fonts.SubsetFonts, report.Fonts.KeptFonts));
        Assert.AreEqual(report.Fonts.BytesBefore, report.Fonts.BytesAfter);
        Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString() == "PS3403"));
        Assert.Contains("Whole Font", diagnostic.Message);
    }

    [TestMethod]
    [Requirement("FR-LOW-066")]
    public void DeckWithoutFonts_HasNothingToDo()
    {
        using Presentation deck = CompressionDecks.Create();

        Assert.AreEqual(new FontCompressionReport(0, 0, 0, 0), PresentationCompressor.SubsetEmbeddedFonts(deck));
    }

    // A deck that was saved with the whole font.
    private static Presentation WithFont(byte[] font, string family)
    {
        using Presentation deck = CompressionDecks.Create();
        AutoShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(CompressionDecks.Inches(0, 0, 3, 1), "ab");
        foreach (Run run in box.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>())
        {
            run.Properties.Latin = new TextFont(family);
        }

        _ = deck.Fonts.AddEmbeddedFont(font, FontEmbeddingScope.AllCharacters);
        return CompressionDecks.Reload(deck);
    }
}
