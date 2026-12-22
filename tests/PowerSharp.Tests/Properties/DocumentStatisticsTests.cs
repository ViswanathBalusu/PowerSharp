// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Properties;

/// <summary>
/// Tests of the document statistics of spec 07 section 6.9: golden values for three synthetic decks (words separated by non-ASCII
/// white space, hidden slides and slide titles, media and fonts), the statistics policies, what is preserved and what the model
/// cannot count yet (T07.05.05, FR-DOM-182).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-182")]
public sealed class DocumentStatisticsTests
{
    private static readonly Guid s_seed = new("c2a8f1d4-6e37-4b95-8d02-7f1e5a3c9b60");

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed, TimeProvider = new TestClock() });
    }

    private static Slide AddSlide(Presentation presentation, bool hidden = false)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.Hidden = hidden;
        return slide;
    }

    // Adds a shape that holds a body whose paragraphs are the given texts; "" is an empty paragraph. The new body starts with one
    // empty paragraph, which is reused for the first text.
    private static TextShape AddText(SlideBase page, params string[] paragraphs)
    {
        var shape = new TextShape(ShapeKind.TextBox);
        page.Shapes.Shapes.Add(shape);
        TextBody body = shape.EnsureTextBody();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
            AppendText(paragraph, paragraphs[i]);
        }

        return shape;
    }

    private static void AppendText(Paragraph paragraph, string text)
    {
        // The paragraph text API splits at the line separators; the tests want the runs and breaks it makes.
        string[] pieces = text.Split('\u000B');
        for (int i = 0; i < pieces.Length; i++)
        {
            if (i > 0)
            {
                _ = paragraph.AppendLineBreak();
            }

            if (pieces[i].Length > 0)
            {
                _ = paragraph.AppendRun(pieces[i]);
            }
        }
    }

    private static TextShape AddTitle(SlideBase page, string text, PlaceholderType type = PlaceholderType.Title)
    {
        TextShape shape = AddText(page, text);
        shape.Placeholder = new Placeholder(type);
        return shape;
    }

    private static void AddRun(TextShape shape, string text, string? typeface)
    {
        var properties = new RunProperties();
        if (typeface is not null)
        {
            properties.Latin = new TextFont(typeface);
        }

        _ = shape.TextBody!.Paragraphs[0].AppendRun(text, properties);
    }

    private static string[] TitlesOf(DocumentStatistics statistics)
    {
        return [.. statistics.TitlesOfParts];
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // ---- deck 1: words and white space ----

    [TestMethod]
    public void Compute_Deck1_SeparatesWordsAtEveryWhiteSpaceCharacterOfUnicode()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AddText(
            slide,
            "Hello world",
            "a\u00A0b",
            "x\u3000y\u2003z",
            string.Empty,
            "   ",
            "one\u200Btwo",
            "tab\tsep\u0085nel",
            "line1\u000Bline2",
            "\u2007lead and trail\u202F",
            "e\u0301t\u00E9");
        Slide second = AddSlide(presentation);
        AddText(second, "Second slide", "\u000B");

        var statistics = DocumentStatistics.Compute(presentation);

        // Paragraphs that are not empty: 1 Hello world (2 words), 2 a b (2), 3 x y z (3), 4 spaces (0), 5 one-ZWSP-two (1),
        // 6 tab sep nel (3), 7 line1 line2 (2), 8 lead and trail (3), 9 one word with a combining mark (1), then the second
        // slide: Second slide (2) and a paragraph of one line break (0). The empty paragraph counts for nothing.
        Assert.AreEqual(2, statistics.Slides);
        Assert.AreEqual(11, statistics.Paragraphs);
        Assert.AreEqual(2 + 2 + 3 + 0 + 1 + 3 + 2 + 3 + 1 + 2 + 0, statistics.Words);
        Assert.AreEqual(0, statistics.HiddenSlides);
        Assert.AreEqual(0, statistics.MultimediaClips);
    }

    [TestMethod]
    public void Compute_CountsParagraphsOfShapesInGroupsAndIgnoresTheOnesWithoutText()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        AddText(slide, "outside one");
        var inner = new TextShape(ShapeKind.TextBox);
        group.Shapes.Add(inner);
        TextBody body = inner.EnsureTextBody();
        AppendText(body.Paragraphs[0], "inside two three");
        slide.Shapes.Shapes.Add(new TextShape(ShapeKind.AutoShape));
        slide.Shapes.Shapes.Add(new AutoShape());

        var statistics = DocumentStatistics.Compute(presentation);

        Assert.AreEqual(2, statistics.Paragraphs);
        Assert.AreEqual(5, statistics.Words);
    }

    [TestMethod]
    public void Compute_CountsTheCachedTextOfFields()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddText(slide, "Page");
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        _ = paragraph.AppendRun(" ");
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        field.CachedText = "12";
        Paragraph empty = shape.TextBody.AddParagraph();
        empty.AppendField(FieldType.SlideNumber).CachedText = string.Empty;

        var statistics = DocumentStatistics.Compute(presentation);

        Assert.AreEqual(1, statistics.Paragraphs, "A field whose cached text is empty leaves the paragraph empty.");
        Assert.AreEqual(2, statistics.Words);
    }

    [TestMethod]
    public void Compute_DoesNotCountNotesLayoutsOrMasters()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AddText(slide, "slide text");
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        AddText(master, "master text that is long");
        var notes = new NotesSlide(presentation);
        AddText(notes, "notes text that is long as well");

        var statistics = DocumentStatistics.Compute(presentation);

        Assert.AreEqual(1, statistics.Paragraphs);
        Assert.AreEqual(2, statistics.Words);
        Assert.IsNull(statistics.Notes);
    }

    [TestMethod]
    public void IsWhiteSpace_IsExactlyTheUnicodeWhiteSpaceProperty()
    {
        int[] expected =
        [
            0x0009, 0x000A, 0x000B, 0x000C, 0x000D, 0x0020, 0x0085, 0x00A0, 0x1680,
            0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006, 0x2007, 0x2008, 0x2009, 0x200A,
            0x2028, 0x2029, 0x202F, 0x205F, 0x3000,
        ];
        var actual = new List<int>();
        for (int c = 0; c <= char.MaxValue; c++)
        {
            if (DocumentStatistics.IsWhiteSpace((char)c))
            {
                actual.Add(c);
            }
        }

        CollectionAssert.AreEqual(expected, actual);
        Assert.AreEqual(25, actual.Count);
        foreach (int notSpace in new[] { 0x001C, 0x001F, 0x00AD, 0x180E, 0x200B, 0x200C, 0x200D, 0x2060, 0xFEFF, 0xD800, 0xE000 })
        {
            Assert.IsFalse(DocumentStatistics.IsWhiteSpace((char)notSpace), "U+" + notSpace.ToString("X4", CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Compute_InTheCultureMatrix_GivesTheSameResultInEveryCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            var results = new List<(int Words, int Paragraphs, string[] Titles)>();
            foreach (string name in new[] { "en-US", "tr-TR", "ar-SA", "th-TH", "ja-JP" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                Presentation presentation = NewPresentation();
                Slide slide = AddSlide(presentation);
                AddTitle(slide, "I\u0130 title");
                AddText(slide, "Hello\u00A0world 12.5 \u0661\u0662", "ARIAL Arial");
                var statistics = DocumentStatistics.Compute(presentation);
                results.Add((statistics.Words, statistics.Paragraphs, TitlesOf(statistics)));
            }

            Assert.IsTrue(results.All(r => r.Words == results[0].Words && r.Paragraphs == results[0].Paragraphs));
            Assert.IsTrue(results.All(r => r.Titles.SequenceEqual(results[0].Titles)));
            Assert.AreEqual(2 + 4 + 2, results[0].Words);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
    // ---- deck 2: hidden slides, titles, heading pairs ----

    [TestMethod]
    public void Compute_Deck2_CountsHiddenSlidesAndTakesTheFirstTitlePlaceholderInPaintOrder()
    {
        Presentation presentation = NewPresentation();

        // 1: a centered title, then a later title that does not count.
        Slide one = AddSlide(presentation);
        AddTitle(one, "Intro", PlaceholderType.CenteredTitle);
        AddTitle(one, "Not this one");

        // 2 (hidden): a body placeholder first, then the title.
        Slide two = AddSlide(presentation, hidden: true);
        AddText(two, "body text here").Placeholder = new Placeholder(PlaceholderType.Body);
        AddTitle(two, "Second");

        // 3 (hidden): the title is inside a group.
        Slide three = AddSlide(presentation, hidden: true);
        var group = new GroupShape();
        three.Shapes.Shapes.Add(group);
        var inner = new TextShape(ShapeKind.TextBox) { Placeholder = new Placeholder(PlaceholderType.Title) };
        group.Shapes.Add(inner);
        AppendText(inner.EnsureTextBody().Paragraphs[0], "Grouped title");

        // 4: the first title placeholder is empty, so the slide has no title although a later one has text.
        Slide four = AddSlide(presentation);
        AddTitle(four, string.Empty);
        AddTitle(four, "Late");

        // 5: no placeholder at all.
        _ = AddSlide(presentation);

        // 6: a title with a line break and a paragraph break reads as one line.
        Slide six = AddSlide(presentation);
        AddTitle(six, "First line\u000Bsecond line", PlaceholderType.Title).TextBody!.AddParagraph("third");

        var statistics = DocumentStatistics.Compute(presentation);

        Assert.AreEqual(6, statistics.Slides);
        Assert.AreEqual(2, statistics.HiddenSlides);
        AssertSequence(TitlesOf(statistics), "Intro", "Second", "Grouped title", string.Empty, string.Empty, "First line second line third");
        AssertSequence(statistics.HeadingPairs, new HeadingPair("Slide Titles", 6));
    }

    [TestMethod]
    public void Compute_ForAPresentationWithoutSlides_CountsZeroAndHasNoHeadingPairs()
    {
        var statistics = DocumentStatistics.Compute(NewPresentation());

        Assert.AreEqual(0, statistics.Slides);
        Assert.AreEqual(0, statistics.HiddenSlides);
        Assert.AreEqual(0, statistics.Paragraphs);
        Assert.AreEqual(0, statistics.Words);
        Assert.AreEqual(0, statistics.MultimediaClips);
        Assert.IsEmpty(statistics.HeadingPairs);
        Assert.IsEmpty(statistics.TitlesOfParts);
    }

    // ---- deck 3: media and fonts ----

    [TestMethod]
    public void Compute_Deck3_CountsAudioAndVideoFramesAndListsTheTypefacesOfTheRunsInOrderOfFirstUse()
    {
        Presentation presentation = NewPresentation();
        Slide one = AddSlide(presentation);
        TextShape title = AddTitle(one, "Media deck");
        AddRun(title, " tail", "Calibri");
        one.Shapes.Shapes.Add(new MediaShape(ShapeKind.Audio));
        one.Shapes.Shapes.Add(new MediaShape(ShapeKind.Picture));
        var group = new GroupShape();
        one.Shapes.Shapes.Add(group);
        group.Shapes.Add(new MediaShape(ShapeKind.Video));

        Slide two = AddSlide(presentation);
        TextShape text = AddText(two, "second");
        AddRun(text, "x", "Arial");
        AddRun(text, "y", "calibri");
        AddRun(text, "z", "+mn-lt");
        AddRun(text, "w", string.Empty);
        AddRun(text, "v", null);
        AddRun(text, "u", "Segoe UI");
        AddRun(text, "t", "ARIAL");
        two.Shapes.Shapes.Add(new MediaShape(ShapeKind.Video));
        two.Shapes.Shapes.Add(new MediaShape(ShapeKind.Audio));

        var statistics = DocumentStatistics.Compute(presentation);

        Assert.AreEqual(4, statistics.MultimediaClips);
        AssertSequence(statistics.HeadingPairs, new HeadingPair("Fonts Used", 3), new HeadingPair("Slide Titles", 2));
        AssertSequence(TitlesOf(statistics), "Calibri", "Arial", "Segoe UI", "Media deck tail", string.Empty);
        Assert.AreEqual(2, statistics.Paragraphs);
        Assert.AreEqual(3 + 1, statistics.Words, "Three words in the title; the runs of the second text join the word second.");
    }

    // ---- policies ----

    [TestMethod]
    public void IsDue_AlwaysAndPreserve_IgnoreTheVersion()
    {
        Presentation presentation = NewPresentation();
        presentation.MarkLoaded();

        Assert.IsTrue(DocumentStatistics.IsDue(presentation, StatisticsPolicy.Always));
        Assert.IsFalse(DocumentStatistics.IsDue(presentation, StatisticsPolicy.Preserve));
        _ = AddSlide(presentation);
        Assert.IsTrue(DocumentStatistics.IsDue(presentation, StatisticsPolicy.Always));
        Assert.IsFalse(DocumentStatistics.IsDue(presentation, StatisticsPolicy.Preserve));
    }

    [TestMethod]
    public void IsDue_UpdateIfModified_ComparesTheVersionWithTheLoadedOne()
    {
        Presentation created = NewPresentation();
        Assert.IsNull(created.LoadedVersion);
        Assert.IsTrue(DocumentStatistics.IsDue(created, StatisticsPolicy.UpdateIfModified), "A created presentation counts as modified.");

        Presentation loaded = NewPresentation();
        _ = AddSlide(loaded);
        loaded.MarkLoaded();
        Assert.AreEqual(loaded.Version, loaded.LoadedVersion);
        Assert.IsFalse(DocumentStatistics.IsDue(loaded, StatisticsPolicy.UpdateIfModified));

        loaded.Properties.Core.Title = "edited";
        Assert.IsTrue(DocumentStatistics.IsDue(loaded, StatisticsPolicy.UpdateIfModified));
    }

    [TestMethod]
    public void ApplyIfDue_WritesTheValuesOnlyWhenDueAndKeepsWhatIsPreserved()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AddTitle(slide, "Only slide");
        AddText(slide, "three little words");
        ExtendedProperties file = presentation.Properties.Extended;
        FillLoadedStatistics(file);
        presentation.MarkLoaded();

        DocumentProperties untouched = presentation.Properties.Clone();
        Assert.IsFalse(DocumentStatistics.ApplyIfDue(presentation, StatisticsPolicy.UpdateIfModified, untouched.Extended));
        Assert.IsFalse(DocumentStatistics.ApplyIfDue(presentation, StatisticsPolicy.Preserve, untouched.Extended));
        Assert.AreEqual(900, untouched.Extended.Slides);

        DocumentProperties always = presentation.Properties.Clone();
        Assert.IsTrue(DocumentStatistics.ApplyIfDue(presentation, StatisticsPolicy.Always, always.Extended));
        ExtendedProperties computed = always.Extended;
        Assert.AreEqual(1, computed.Slides);
        Assert.AreEqual(0, computed.HiddenSlides);
        Assert.AreEqual(2, computed.Paragraphs);
        Assert.AreEqual(2 + 3, computed.Words);
        Assert.AreEqual(0, computed.MultimediaClips);
        Assert.AreEqual(950, computed.Notes, "The model cannot count notes yet, so the count of the file stays.");
        Assert.AreEqual(901, computed.Characters);
        Assert.AreEqual(902, computed.CharactersWithSpaces);
        Assert.AreEqual(903, computed.Lines);
        Assert.AreEqual(904, computed.Pages);
        Assert.AreEqual("On-screen Show (4:3)", computed.PresentationFormat);
        AssertSequence(computed.HeadingPairs.ToArray(), new HeadingPair("Slide Titles", 1));
        AssertSequence(computed.TitlesOfParts.ToArray(), "Only slide");

        Assert.AreEqual(900, file.Slides, "The model keeps the values of the file.");
        Assert.IsEmpty(file.TitlesOfParts);
    }

    [TestMethod]
    public void ApplyIfDue_UpdateIfModified_ComputesOnceThePresentationChanged()
    {
        Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);
        FillLoadedStatistics(presentation.Properties.Extended);
        presentation.MarkLoaded();
        _ = AddSlide(presentation, hidden: true);

        DocumentProperties copy = presentation.Properties.Clone();
        Assert.IsTrue(DocumentStatistics.ApplyIfDue(presentation, StatisticsPolicy.UpdateIfModified, copy.Extended));

        Assert.AreEqual(2, copy.Extended.Slides);
        Assert.AreEqual(1, copy.Extended.HiddenSlides);
        AssertSequence(copy.Extended.TitlesOfParts.ToArray(), string.Empty, string.Empty);
    }

    [TestMethod]
    public void Prepare_RunsTheStatisticsOnTheCopyOnly()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AddTitle(slide, "Hello");
        long version = presentation.Version;

        DocumentProperties alwaysCopy = PropertyUpdatePolicy.Prepare(presentation, new SaveOptions { Statistics = StatisticsPolicy.Always });
        DocumentProperties defaultCopy = PropertyUpdatePolicy.Prepare(presentation, new SaveOptions());
        DocumentProperties preserveCopy = PropertyUpdatePolicy.Prepare(presentation, new SaveOptions { Statistics = StatisticsPolicy.Preserve });

        Assert.AreEqual(1, alwaysCopy.Extended.Slides);
        Assert.AreEqual(1, alwaysCopy.Extended.Words);
        Assert.AreEqual(1, defaultCopy.Extended.Slides, "The default recomputes when the presentation was not loaded.");
        Assert.IsNull(preserveCopy.Extended.Slides);
        Assert.IsNull(presentation.Properties.Extended.Slides);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Compute_IsDeterministic()
    {
        DocumentStatistics First()
        {
            Presentation presentation = NewPresentation();
            Slide slide = AddSlide(presentation);
            AddTitle(slide, "T");
            AddRun(AddText(slide, "a b"), "c", "Arial");
            return DocumentStatistics.Compute(presentation);
        }

        DocumentStatistics a = First();
        DocumentStatistics b = First();

        Assert.AreEqual(a.Words, b.Words);
        CollectionAssert.AreEqual(a.HeadingPairs.ToArray(), b.HeadingPairs.ToArray());
        CollectionAssert.AreEqual(a.TitlesOfParts.ToArray(), b.TitlesOfParts.ToArray());
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DocumentStatistics.Compute(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => DocumentStatistics.IsDue(null!, StatisticsPolicy.Always));
        Assert.ThrowsExactly<ArgumentNullException>(
            () => DocumentStatistics.ApplyIfDue(null!, StatisticsPolicy.Always, new DocumentProperties().Extended));
        Assert.ThrowsExactly<ArgumentNullException>(() => DocumentStatistics.ApplyIfDue(new Presentation(), StatisticsPolicy.Always, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => DocumentStatistics.Compute(new Presentation()).ApplyTo(null!));
    }

    private static void FillLoadedStatistics(ExtendedProperties extended)
    {
        extended.Slides = 900;
        extended.HiddenSlides = 901;
        extended.Notes = 950;
        extended.Paragraphs = 902;
        extended.Words = 903;
        extended.Characters = 901;
        extended.CharactersWithSpaces = 902;
        extended.Lines = 903;
        extended.MultimediaClips = 905;
        extended.Pages = 904;
        extended.PresentationFormat = "On-screen Show (4:3)";
    }

    // ---- test shapes ----

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private readonly ShapeKind _kind;
        private TextBody? _textBody;

        public TextShape(ShapeKind kind)
        {
            _kind = kind;
        }

        public override ShapeKind Kind => _kind;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }

    /// <summary>A shape of a kind that the model does not implement yet, such as an audio or video frame (chapters 14 and 15).</summary>
    private sealed class MediaShape : Shape
    {
        private readonly ShapeKind _kind;

        public MediaShape(ShapeKind kind)
        {
            _kind = kind;
        }

        public override ShapeKind Kind => _kind;
    }
}
