// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Benchmarks.Scene;
using PowerSharp.CorpusGen;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Performance;

/// <summary>The decks of the scene benchmarks have what the budgets of spec 24 section 8 are about, and stay the same (T24.27.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-019")]
public sealed class BenchmarkDeckTests
{
    public static IEnumerable<object[]> Decks => SceneBenchmarkDecks.All.Select(static deck => new object[] { deck.Id });

    /// <summary>A hash that changed means that results before and after it cannot be compared. Put the new one into SceneBenchmarkDecks when the change is wanted.</summary>
    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void ADeck_HasItsSlidesAndItsContentHash(string id)
    {
        SceneBenchmarkDeck deck = SceneBenchmarkDecks.All.Single(deck => deck.Id == id);
        using Presentation presentation = deck.Create();
        using Presentation again = deck.Create();

        Assert.AreEqual(deck.Slides, presentation.Slides.Count);
        string hash = SceneBenchmarkDecks.Hash(presentation);
        Assert.AreEqual(hash, SceneBenchmarkDecks.Hash(again));
        Assert.AreEqual(deck.ContentHash, hash);
    }

    [TestMethod]
    [Requirement("NFR-SCN-001")]
    public void TheTypicalSlide_Has40ShapesTwoImagesAnd500Glyphs()
    {
        using Presentation presentation = SceneBenchmarkDecks.Typical.Create();
        Shape[] shapes = [.. presentation.Slides[0].Shapes.Shapes];

        Assert.HasCount(40, shapes);
        Assert.AreEqual(2, shapes.OfType<PictureFrame>().Count());
        Assert.AreEqual(500, shapes.Sum(Glyphs));
    }

    [TestMethod]
    [Requirement("NFR-SCN-002")]
    public void TheDeckOf100Slides_HasOneMasterThreeLayoutsAndMixedContent()
    {
        using Presentation presentation = SceneBenchmarkDecks.Hundred.Create();
        Shape[] shapes = [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes)];

        Assert.AreEqual(1, presentation.Masters.Count);
        Assert.AreEqual(3, presentation.Layouts.Count);
        Assert.AreEqual(3, presentation.Slides.Select(static slide => slide.Layout).Distinct().Count());
        Assert.AreEqual(25, presentation.Slides.Count(static slide => slide.Shapes.Shapes.Count == TypicalSlide.ShapeCount));
        Assert.AreEqual(50, shapes.OfType<PictureFrame>().Count());
        Assert.AreEqual(13, shapes.Count(static shape => shape.Kind == ShapeKind.Table));
        Assert.AreEqual(12, shapes.Count(static shape => shape.Kind == ShapeKind.Chart));
        Assert.AreEqual(5, shapes.Count(static shape => shape.Kind == ShapeKind.SmartArt));
    }

    [TestMethod]
    [Requirement("NFR-SCN-004")]
    public void TheDeckOf50Slides_HasOneLayout()
    {
        using Presentation presentation = SceneBenchmarkDecks.SingleLayout.Create();

        Assert.AreEqual(1, presentation.Masters.Count);
        Assert.AreEqual(1, presentation.Layouts.Count);
    }

    [TestMethod]
    [Requirement("NFR-SCN-003")]
    [Requirement("NFR-SCN-007")]
    public void TheOtherDecks_HaveTheirNotesAndWarpedGlyphs()
    {
        using Presentation notes = SceneBenchmarkDecks.Notes.Create();
        using Presentation warped = SceneBenchmarkDecks.Warped.Create();
        AutoShape arch = warped.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single();

        Assert.IsTrue(notes.Slides.All(static slide => Glyphs(slide.Notes!.NotesText) == SceneBenchmarkDecks.NotesGlyphs));
        Assert.IsNotNull(arch.TextBody!.Properties.Warp);
        Assert.AreEqual(SceneBenchmarkDecks.WarpedGlyphs, Glyphs(arch));
    }

    private static int Glyphs(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => Glyphs(auto.TextBody),
            Table table => table.Rows.SelectMany(static row => row.Cells).Sum(static cell => Glyphs(cell.TextBody)),
            _ => 0,
        };
    }

    private static int Glyphs(TextBody? body)
    {
        return body?.Paragraphs.Sum(static paragraph => paragraph.Text.Count(static character => !char.IsWhiteSpace(character))) ?? 0;
    }
}
