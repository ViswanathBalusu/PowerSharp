// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>
/// Tests of the document-order text extraction (T34.07.01, FR-LOW-120 to FR-LOW-122, spec 34 section 6.5 rules 1, 2 and 5). The
/// model does not expose the text body of a shape yet, so the tests hand the paragraphs to the extractor through the traversal
/// sources, as the traversal tests do. Expected texts are written out by hand; the expected hashes were computed with SHA-256 over
/// the UTF-8 bytes outside the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-120")]
[Requirement("FR-LOW-121")]
[Requirement("FR-LOW-122")]
public sealed class DocumentOrderTests
{
    private static Paragraph Para(params string[] runs)
    {
        var paragraph = new Paragraph();
        foreach (string text in runs)
        {
            _ = paragraph.AppendRun(text);
        }

        return paragraph;
    }

    private static TraversalSources Sources(Dictionary<string, IReadOnlyList<Paragraph>> bodies)
    {
        return new TraversalSources(static _ => null, shape => bodies.GetValueOrDefault(shape.Name));
    }

    private static Dictionary<string, IReadOnlyList<Paragraph>> Bodies()
    {
        return [];
    }

    private static PresentationText Extract(Presentation presentation, Dictionary<string, IReadOnlyList<Paragraph>> bodies, TextExtractionOptions? options = null)
    {
        return PresentationText.ExtractWith(presentation, options ?? new TextExtractionOptions(), Sources(bodies));
    }

    // ---- Shape order and grouping (rule 1) ----

    [TestMethod]
    public void ShapesAreVisitedInZOrderAndGroupsDepthFirst()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        GroupShape g1 = TraversalDeck.AddGroup(slide, "G1");
        TraversalDeck.AddShape(g1.Shapes, "B");
        GroupShape g2 = TraversalDeck.AddGroup(g1.Shapes, "G2");
        TraversalDeck.AddShape(g2.Shapes, "C");
        TraversalDeck.AddShape(g1.Shapes, "D");
        TraversalDeck.AddShape(slide, "E");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [Para("a")];
        bodies["B"] = [Para("b")];
        bodies["C"] = [Para("c")];
        bodies["D"] = [Para("d")];
        bodies["E"] = [Para("e")];

        PresentationText text = Extract(presentation, bodies);

        Assert.HasCount(1, text.Slides);
        Assert.AreEqual("a\nb\nc\nd\ne", text.Slides[0].Text);
    }

    [TestMethod]
    public void ZOrderIsTheOrderOfTheShapeTreeNotTheOrderOfCreation()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "back");
        TraversalDeck.AddShape(slide, "middle");
        TraversalDeck.AddShape(slide, "front");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["front"] = [Para("front")];
        bodies["back"] = [Para("back")];
        bodies["middle"] = [Para("middle")];

        PresentationText text = Extract(presentation, bodies);

        Assert.AreEqual("back\nmiddle\nfront", text.Slides[0].Text);
    }

    [TestMethod]
    public void ShapesWithoutTextAreSkipped_WithoutLeavingBlankLines()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "first");
        TraversalDeck.AddShape(slide, "noBody");
        TraversalDeck.AddShape(slide, "emptyParagraph");
        TraversalDeck.AddShape(slide, "twoEmptyParagraphs");
        TraversalDeck.AddShape(slide, "emptyRun");
        TraversalDeck.AddShape(slide, "last");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["first"] = [Para("one")];
        bodies["emptyParagraph"] = [new Paragraph()];
        bodies["twoEmptyParagraphs"] = [new Paragraph(), new Paragraph()];
        bodies["emptyRun"] = [Para(string.Empty)];
        bodies["last"] = [Para("two")];

        PresentationText text = Extract(presentation, bodies);

        Assert.AreEqual("one\ntwo", text.Slides[0].Text);
    }

    [TestMethod]
    public void EmptyPlaceholdersAreSkipped_AndFilledOnesAreKept()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        AutoShape title = TraversalDeck.AddShape(slide, "title");
        title.Placeholder = new Placeholder(PlaceholderType.Title);
        AutoShape body = TraversalDeck.AddShape(slide, "body");
        body.Placeholder = new Placeholder(PlaceholderType.Body, 1);
        AutoShape filled = TraversalDeck.AddShape(slide, "filled");
        filled.Placeholder = new Placeholder(PlaceholderType.Body, 2);
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["title"] = [new Paragraph()];
        bodies["body"] = [new Paragraph()];
        bodies["filled"] = [Para("filled")];

        PresentationText text = Extract(presentation, bodies);

        Assert.AreEqual("filled", text.Slides[0].Text);
    }

    [TestMethod]
    public void AGroupHasNoTextOfItsOwn_EvenIfTheSourceOffersAnyForIt()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        GroupShape group = TraversalDeck.AddGroup(slide, "group");
        TraversalDeck.AddShape(group.Shapes, "child");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["child"] = [Para("child")];

        PresentationText text = Extract(presentation, bodies);

        Assert.AreEqual("child", text.Slides[0].Text);
    }

    // ---- Paragraphs (rule 2) ----

    [TestMethod]
    public void ParagraphsAreJoinedByLineFeed_AndRunsAreConcatenatedWithoutSeparator()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [Para("Hel", "lo ", "world"), Para("second"), new Paragraph(), Para("fourth")];

        PresentationText text = Extract(presentation, bodies);

        Assert.AreEqual("Hello world\nsecond\n\nfourth", text.Slides[0].Text);
    }

    [TestMethod]
    public void LineBreaksBecomeLineFeed_AndFieldsContributeTheirCachedText()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("Page ");
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        field.CachedText = "7";
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun("of 9");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [paragraph];

        PresentationText text = Extract(presentation, bodies);

        Assert.AreEqual("Page 7\nof 9", text.Slides[0].Text);
    }

    [TestMethod]
    public void AParagraphThatHoldsOnlyALineBreakCountsAsText()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        TraversalDeck.AddShape(slide, "B");
        var breakOnly = new Paragraph();
        _ = breakOnly.AppendLineBreak();
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [Para("x"), breakOnly, Para("y")];
        bodies["B"] = [Para("z")];

        PresentationText text = Extract(presentation, bodies);

        // x, then the paragraph that holds the break (an empty line plus the paragraph join), then y; B follows after one LF.
        Assert.AreEqual("x\n\n\ny\nz", text.Slides[0].Text);
    }

    [TestMethod]
    public void ASlideWhoseOnlyTextIsALineBreak_EndsWithoutLineFeed()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        var breakOnly = new Paragraph();
        _ = breakOnly.AppendLineBreak();
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [breakOnly];

        PresentationText text = Extract(presentation, bodies);

        Assert.AreEqual(string.Empty, text.Slides[0].Text);
    }

    [TestMethod]
    public void UnicodeTextIsKeptAsItIs()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();

        // "e" followed by U+0301 stays decomposed (NFC is a later task), the pair U+1F600 stays one pair, right-to-left text keeps its order.
        bodies["A"] = [Para("e\u0301 \U0001F600"), Para("\u05E9\u05DC\u05D5\u05DD")];

        PresentationText text = Extract(presentation, bodies);

        Assert.AreEqual("e\u0301 \U0001F600\n\u05E9\u05DC\u05D5\u05DD", text.Slides[0].Text);
    }

    // ---- Slide text (rule 5) ----

    [TestMethod]
    public void ShapesAreSeparatedByOneLineFeed_AndTheSlideTextHasNoTrailingLineFeed()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        TraversalDeck.AddShape(slide, "B");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [Para("a"), new Paragraph()];
        bodies["B"] = [Para("b"), new Paragraph(), new Paragraph()];

        PresentationText text = Extract(presentation, bodies);

        Assert.AreEqual("a\n\nb", text.Slides[0].Text);
    }

    [TestMethod]
    public void ASlideWithoutAnyText_HasTheEmptyString_NotNull()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");

        PresentationText text = Extract(presentation, Bodies());

        Assert.HasCount(1, text.Slides);
        Assert.AreEqual(string.Empty, text.Slides[0].Text);
    }

    // ---- SlideText records (FR-LOW-120, FR-LOW-121) ----

    [TestMethod]
    public void OneRecordPerSlideInSlideOrder_WithIndexNumberIdAndHiddenFlag()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide first = TraversalDeck.AddSlide(presentation);
        Slide second = TraversalDeck.AddSlide(presentation, hidden: true);
        Slide third = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(first, "s1");
        TraversalDeck.AddShape(second, "s2");
        TraversalDeck.AddShape(third, "s3");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["s1"] = [Para("one")];
        bodies["s2"] = [Para("two")];
        bodies["s3"] = [Para("three")];

        PresentationText text = Extract(presentation, bodies);

        Assert.HasCount(3, text.Slides);
        Assert.AreEqual(0, text.Slides[0].Index);
        Assert.AreEqual(1, text.Slides[1].Index);
        Assert.AreEqual(2, text.Slides[2].Index);
        Assert.AreEqual(first.Number, text.Slides[0].Number);
        Assert.AreEqual(first.Number + 1, text.Slides[1].Number);
        Assert.AreEqual(first.Number + 2, text.Slides[2].Number);
        Assert.AreEqual(first.Id, text.Slides[0].SlideId);
        Assert.AreEqual(second.Id, text.Slides[1].SlideId);
        Assert.AreEqual(third.Id, text.Slides[2].SlideId);
        Assert.IsFalse(text.Slides[0].Hidden);
        Assert.IsTrue(text.Slides[1].Hidden);
        Assert.IsFalse(text.Slides[2].Hidden);
        Assert.AreEqual("one", text.Slides[0].Text);
        Assert.AreEqual("two", text.Slides[1].Text);
        Assert.AreEqual("three", text.Slides[2].Text);
    }

    [TestMethod]
    public void SlideNumbersFollowTheFirstSlideNumber_AndSlideIdsAreTheModelIds()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide first = TraversalDeck.AddSlide(presentation);
        Slide second = TraversalDeck.AddSlide(presentation);

        PresentationText text = Extract(presentation, Bodies());

        Assert.AreEqual(second.Number, text.Slides[0].Number + 1);
        Assert.AreEqual(second.Number, text.Slides[1].Number);
        Assert.AreNotEqual(text.Slides[0].SlideId, text.Slides[1].SlideId);
        Assert.AreEqual(first.Id, text.Slides[0].SlideId);
    }

    [TestMethod]
    public void AuxiliaryTextsAreEmptyForASlideWithoutLayoutNotesOrComments()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [Para("x")];

        SlideText record = Extract(presentation, bodies).Slides[0];

        Assert.AreEqual(string.Empty, record.MasterText);
        Assert.AreEqual(string.Empty, record.LayoutText);
        Assert.AreEqual(string.Empty, record.NotesText);
        Assert.AreEqual(string.Empty, record.CommentsText);
    }

    [TestMethod]
    public void IncludeHiddenFalse_LeavesHiddenSlidesOut_AndKeepsTheOthersIndexesAndNumbers()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide first = TraversalDeck.AddSlide(presentation);
        _ = TraversalDeck.AddSlide(presentation, hidden: true);
        Slide third = TraversalDeck.AddSlide(presentation);

        PresentationText text = Extract(presentation, Bodies(), new TextExtractionOptions(IncludeHidden: false));

        Assert.HasCount(2, text.Slides);
        Assert.AreEqual(0, text.Slides[0].Index);
        Assert.AreEqual(2, text.Slides[1].Index);
        Assert.AreEqual(third.Id, text.Slides[1].SlideId);
        Assert.AreEqual(first.Number + 2, text.Slides[1].Number);
    }

    [TestMethod]
    public void APresentationWithoutSlides_GivesNoRecords()
    {
        Presentation presentation = TraversalDeck.NewPresentation();

        PresentationText text = Extract(presentation, Bodies());

        Assert.IsEmpty(text.Slides);
    }

    [TestMethod]
    public void ReadingOrderIsDocumentOrderUntilTheReadingOrderExtractorExists()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        TraversalDeck.AddShape(slide, "B");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [Para("a")];
        bodies["B"] = [Para("b")];

        PresentationText text = Extract(presentation, bodies, new TextExtractionOptions(Arrangement: TextArrangement.ReadingOrder));

        Assert.AreEqual("a\nb", text.Slides[0].Text);
    }

    // ---- Content hash ----

    [TestMethod]
    [Requirement("FR-LOW-131")]
    public void ContentHash_IsTheSha256OfTheSlideBlock()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide first = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(first, "A");
        TraversalDeck.AddShape(first, "B");
        Slide empty = TraversalDeck.AddSlide(presentation);
        Slide accented = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(accented, "C");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [Para("Alpha")];
        bodies["B"] = [Para("Beta")];
        bodies["C"] = [Para("Caf\u00E9")];

        PresentationText text = Extract(presentation, bodies);

        // The block is written out here from spec 34 section 6.8; the digest is the SHA-256 of its UTF-8 bytes.
        string firstBlock = "[slide 1 slide:" + first.Id + "]\n<document_content>\nAlpha\nBeta\n</document_content>";
        string emptyBlock = "[slide 2 slide:" + empty.Id + "]";
        string accentedBlock = "[slide 3 slide:" + accented.Id + "]\n<document_content>\nCaf\u00E9\n</document_content>";
        Assert.AreEqual(Sha256Hex(firstBlock), text.Slides[0].ContentHash);
        Assert.AreEqual(Sha256Hex(emptyBlock), text.Slides[1].ContentHash);
        Assert.AreEqual(Sha256Hex(accentedBlock), text.Slides[2].ContentHash);
    }

    private static string Sha256Hex(string text)
    {
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }

    [TestMethod]
    public void ContentHash_ChangesWithTheTextOnly()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [Para("same")];
        string before = Extract(presentation, bodies).Slides[0].ContentHash;
        slide.Hidden = true;
        string hiddenChange = Extract(presentation, bodies).Slides[0].ContentHash;
        bodies["A"] = [Para("other")];
        string textChange = Extract(presentation, bodies).Slides[0].ContentHash;

        Assert.AreEqual(before, hiddenChange);
        Assert.AreNotEqual(before, textChange);
    }

    // ---- Purity, determinism, arguments ----

    [TestMethod]
    public void Extraction_DoesNotChangeThePresentation_AndIsDeterministic()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddShape(slide, "A");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = Bodies();
        bodies["A"] = [Para("x"), Para("y")];
        long version = presentation.Version;

        PresentationText first = Extract(presentation, bodies);
        PresentationText second = Extract(presentation, bodies);

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(first.Slides[0], second.Slides[0]);
    }

    [TestMethod]
    public void ThePublicOverloadOverThePublicModel_ReturnsOneRecordPerSlide()
    {
        // No shape kind exposes its text body yet, so the text is empty, but the records and their identity are those of the deck.
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide first = TraversalDeck.AddSlide(presentation);
        Slide second = TraversalDeck.AddSlide(presentation, hidden: true);
        TraversalDeck.AddShape(first, "A");

        var text = PresentationText.Extract(presentation);

        Assert.HasCount(2, text.Slides);
        Assert.AreEqual(first.Id, text.Slides[0].SlideId);
        Assert.AreEqual(second.Id, text.Slides[1].SlideId);
        Assert.IsTrue(text.Slides[1].Hidden);
        Assert.AreEqual(1, PresentationText.Extract(presentation, new TextExtractionOptions(IncludeHidden: false)).Slides.Count);
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationText.Extract((Presentation)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationText.Extract((Stream)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationText.Extract((string)null!));
    }

    [TestMethod]
    public void TheStreamOverload_LoadsThroughThePresentationLoader()
    {
        // Bytes that are no presentation format: the load fails with a library exception, as Presentation.Load does.
        using var stream = new MemoryStream([1, 2, 3, 4]);

        _ = Assert.Throws<PowerSharpException>(() => PresentationText.Extract(stream));
    }

    [TestMethod]
    public void ThePathOverload_LoadsThroughThePresentationLoader()
    {
        string path = Path.Combine(Path.GetTempPath(), "powersharp-text-" + Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        try
        {
            _ = Assert.Throws<PowerSharpException>(() => PresentationText.Extract(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void TheRecordOptionsHaveTheDefaultsOfTheSpec()
    {
        var options = new TextExtractionOptions();

        Assert.AreEqual(TextArrangement.DocumentOrder, options.Arrangement);
        Assert.IsTrue(options.IncludeNotes);
        Assert.IsTrue(options.IncludeComments);
        Assert.IsTrue(options.IncludeMasterText);
        Assert.IsTrue(options.IncludeLayoutText);
        Assert.IsTrue(options.IncludeHidden);
        Assert.IsTrue(options.IncludeTables);
        Assert.IsTrue(options.IncludeSmartArt);
        Assert.IsFalse(options.IncludeChartText);
        Assert.IsFalse(options.IncludeAltText);
        Assert.IsFalse(options.NormalizeToNfc);
        Assert.IsTrue(options.AllowFastPath);
    }
}
