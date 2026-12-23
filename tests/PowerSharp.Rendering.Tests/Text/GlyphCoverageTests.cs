// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>Which characters have a font (T12.13.05). The font of the deck has U+0020 to U+007E.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-075")]
public sealed class GlyphCoverageTests
{
    [TestMethod]
    public void MissingCharacters_HaveTheirPlaces()
    {
        using var deck = new FitTestDeck();
        RemoveDecorations(deck.Presentation);
        TextBody first = deck.AddTextBox("a\u4E2Db\u0416\u4E2D");
        Table table = deck.Slide.Shapes.Shapes.AddTable(1, 1, FitTestDeck.Bounds(0, 0, 100, 40));
        TextBody cell = table.Rows[0].Cells[0].TextBody!;
        cell.Paragraphs[0].AppendRun("\u4E2D");
        long version = deck.Presentation.Version;

        GlyphCoverageReport report = deck.Presentation.AnalyzeGlyphCoverage(deck.Fonts);

        CollectionAssert.AreEqual(new[] { new Rune(0x416), new Rune(0x4E2D) }, report.Missing.Select(static m => m.Character).ToArray());
        var run = ElementRef.Of(first.Paragraphs[0].Items[0]);
        CollectionAssert.AreEqual(new[] { run }, report.Missing[0].Refs.ToArray());
        CollectionAssert.AreEqual(new[] { run, ElementRef.Of(cell.Paragraphs[0].Items[^1]) }, report.Missing[1].Refs.ToArray());
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void Fonts_AreCountedPerScript()
    {
        using var deck = new FitTestDeck();
        RemoveDecorations(deck.Presentation);
        _ = deck.AddTextBox("abc\nde");

        ScriptFont font = deck.Presentation.AnalyzeGlyphCoverage(deck.Fonts).Fonts.Single();

        Assert.AreEqual((UnicodeScript.Latin, deck.Fonts.GetFamilies()[0].Name, 5), (font.Script, font.Family, font.CharacterCount));
    }

    [TestMethod]
    public void DeckWhoseTextHasFonts_HasNoMissingCharacters()
    {
        using var deck = new FitTestDeck();
        RemoveDecorations(deck.Presentation);
        _ = deck.AddTextBox("a\tb c");

        Assert.IsEmpty(deck.Presentation.AnalyzeGlyphCoverage(deck.Fonts).Missing, "Tabs and line ends need no glyph.");
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => deck.Presentation.AnalyzeGlyphCoverage(deck.Fonts, new CancellationToken(canceled: true)));
    }

    // The layouts of a new deck have text of their own.
    private static void RemoveDecorations(Presentation presentation)
    {
        foreach (Shape shape in presentation.Layouts.SelectMany(static layout => layout.Shapes.Shapes).Where(static shape => shape.Placeholder is null).ToArray())
        {
            _ = shape.Tree!.Shapes.Remove(shape);
        }
    }
}
