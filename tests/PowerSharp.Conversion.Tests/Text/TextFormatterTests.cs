// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>
/// Tests of the text normalization and of the plain-text, Markdown and JSON forms of <see cref="PresentationText"/> (T34.07.05,
/// FR-LOW-128 and FR-LOW-129, spec 34 section 6.7). Every expected string is written out by hand from the rules of the specification;
/// the JSON is validated against <c>schemas/agent/presentation-text.schema.json</c> with <see cref="JsonSchemaSubset"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-128")]
[Requirement("FR-LOW-129")]
public sealed class TextFormatterTests
{
    private const string NoHash = "0000000000000000000000000000000000000000000000000000000000000000";

    private static SlideText Block(
        int number,
        string text = "",
        string notes = "",
        string comments = "",
        string master = "",
        string layout = "",
        bool hidden = false,
        uint id = 256)
    {
        return new SlideText(number - 1, number, id, hidden, text, master, layout, notes, comments, NoHash);
    }

    private static PresentationText Deck(params SlideText[] slides)
    {
        return new PresentationText([.. slides]);
    }

    private static Paragraph Para(string text)
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun(text);
        return paragraph;
    }

    // A paragraph whose lines are separated by line break items, the only way the model holds a line break inside a paragraph.
    private static Paragraph Lines(params string[] lines)
    {
        var paragraph = new Paragraph();
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                _ = paragraph.AppendLineBreak();
            }

            _ = paragraph.AppendRun(lines[i]);
        }

        return paragraph;
    }

    // Extracts a slide with one shape that holds the paragraphs, as the other text tests do.
    private static SlideText ExtractOne(IReadOnlyList<Paragraph> paragraphs, TextExtractionOptions? options = null)
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        _ = TraversalDeck.AddShape(slide, "A");
        var sources = new TraversalSources(static _ => null, shape => shape.Name == "A" ? paragraphs : null);
        return PresentationText.ExtractWith(presentation, options ?? new TextExtractionOptions(), sources).Slides[0];
    }

    // A culture that formats numbers and dates differently from the invariant one, or the invariant culture when the process has none.
    private static CultureInfo OtherCulture()
    {
        try
        {
            return CultureInfo.GetCultureInfo("ar-SA");
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    private static JsonSchemaSubset LoadSchema(out JsonDocument document)
    {
        string path = Path.Combine(FindRepositoryRoot(), "schemas", "agent", "presentation-text.schema.json");
        document = JsonDocument.Parse(File.ReadAllText(path));
        return new JsonSchemaSubset(document.RootElement);
    }

    private static IReadOnlyList<string> Validate(string json)
    {
        JsonSchemaSubset schema = LoadSchema(out JsonDocument schemaDocument);
        using (schemaDocument)
        {
            using var instance = JsonDocument.Parse(json);
            return schema.Validate(instance.RootElement);
        }
    }

    // ---- Normalization (FR-LOW-129) ----

    [TestMethod]
    public void EveryLineBreakBecomesLf_AVerticalTabInsideAParagraphIncluded()
    {
        // The model refuses CR, LF and VT inside a run, so these reach the normalization from other sources (comments, scanners).
        Assert.AreEqual("one\ntwo\nthree\nfour\nfive", TextFormatters.NormalizeText("one\r\ntwo\rthree\u000Bfour\nfive", nfc: false));
        Assert.AreEqual("a\n\nb", TextFormatters.NormalizeText("a\r\n\r\nb", nfc: false));
        Assert.AreEqual("a\n\nb", TextFormatters.NormalizeText("a\r\rb", nfc: false));
        Assert.AreEqual("a\n\nb", TextFormatters.NormalizeText("a\u000B\nb", nfc: false));
        Assert.AreEqual("one\ntwo", ExtractOne([Lines("one", "two")]).Text);
    }

    [TestMethod]
    public void WhiteSpaceAtTheEndOfALineIsRemoved_AtTheStartAndInsideItIsKept()
    {
        SlideText text = ExtractOne([Para("a \t "), Para("  b  c  "), Para("d\u00A0"), Para("   "), Para("e")]);

        Assert.AreEqual("a\n  b  c\nd\n\ne", text.Text);
    }

    [TestMethod]
    public void WhiteSpaceBeforeALineBreakInsideAParagraphIsRemovedToo()
    {
        Assert.AreEqual("a\nb\nc", ExtractOne([Lines("a  ", "b \t", "c")]).Text);
        Assert.AreEqual("a\nb\nc", TextFormatters.NormalizeText("a  \u000Bb \r\nc", nfc: false));
    }

    [TestMethod]
    public void TheTextEndsWithoutLf_EvenWhenTheLastLinesAreBlankAfterTrimming()
    {
        Assert.AreEqual("a", ExtractOne([Para("a"), Para("   ")]).Text);
        Assert.AreEqual("a", ExtractOne([Lines("a", string.Empty, " ")]).Text);
    }

    [TestMethod]
    public void ATextThatIsAlreadyNormalizedIsNotCopied()
    {
        var slide = new SlideText(0, 1, 256, false, "a\nb", "m", "l", "n", "Ada: x\n  Bob: y", NoHash);

        Assert.AreSame(slide, TextFormatters.Normalize(slide, nfc: false));
    }

    [TestMethod]
    public void AllFiveTextsOfASlideAreNormalized_AndTheHashFollowsTheNormalizedText()
    {
        var messy = new SlideText(0, 1, 256, false, "t \r\nu\u000B", "m \n", "l\r", "n  \r\n\r\n", "Ada: x \n  Bob: y  ", NoHash);

        SlideText normalized = TextFormatters.Normalize(messy, nfc: false);

        Assert.AreEqual("t\nu", normalized.Text);
        Assert.AreEqual("m", normalized.MasterText);
        Assert.AreEqual("l", normalized.LayoutText);
        Assert.AreEqual("n", normalized.NotesText);
        Assert.AreEqual("Ada: x\n  Bob: y", normalized.CommentsText);
        Assert.AreNotEqual(NoHash, normalized.ContentHash);
        Assert.AreEqual(SlideText.ComputeContentHash("t\nu", "m", "l", "n", "Ada: x\n  Bob: y"), normalized.ContentHash);
    }

    [TestMethod]
    public void TheFormFeedIsNotALineBreak_ItStaysInsideTheLineAndIsTrimmedAtItsEnd()
    {
        Assert.AreEqual("a\u000Cb", TextFormatters.NormalizeText("a\u000Cb", nfc: false));
        Assert.AreEqual("a\nb", TextFormatters.NormalizeText("a\u000C\nb", nfc: false));
    }

    [TestMethod]
    public void Nfc_ComposesWhenTheOptionIsSet_AndLeavesTheTextAloneOtherwise()
    {
        // e + COMBINING ACUTE ACCENT, and the Hangul jamo L + V + T of the syllable U+D55C.
        const string Decomposed = "caf\u0065\u0301 \u1112\u1161\u11AB";
        const string Composed = "caf\u00E9 \uD55C";

        Assert.AreEqual(Decomposed, ExtractOne([Para(Decomposed)]).Text);
        Assert.AreEqual(Composed, ExtractOne([Para(Decomposed)], new TextExtractionOptions(NormalizeToNfc: true)).Text);
        Assert.AreEqual(Composed, ExtractOne([Para(Composed)], new TextExtractionOptions(NormalizeToNfc: true)).Text);
    }

    [TestMethod]
    public void Nfc_AppliesToEveryTextAndTheHashIsTheHashOfTheNormalizedText()
    {
        var decomposed = new SlideText(0, 1, 256, false, "e\u0301", "a\u030A", "n\u0303", "o\u0308", "Ada: u\u0308", NoHash);


        SlideText normalized = TextFormatters.Normalize(decomposed, nfc: true);

        Assert.AreEqual("\u00E9", normalized.Text);
        Assert.AreEqual("\u00E5", normalized.MasterText);
        Assert.AreEqual("\u00F1", normalized.LayoutText);
        Assert.AreEqual("\u00F6", normalized.NotesText);
        Assert.AreEqual("Ada: \u00FC", normalized.CommentsText);
        Assert.AreEqual(SlideText.ComputeContentHash("\u00E9", "\u00E5", "\u00F1", "\u00F6", "Ada: \u00FC"), normalized.ContentHash);
        Assert.AreNotEqual(SlideText.ComputeContentHash("e\u0301", "a\u030A", "n\u0303", "o\u0308", "Ada: u\u0308"), normalized.ContentHash);
    }

    [TestMethod]
    public void Nfc_ReordersCombiningMarksByCombiningClass()
    {
        // a + COMBINING ACUTE (class 230) + COMBINING DOT BELOW (class 220) is a with dot below and acute: U+1EA1 U+0301.
        Assert.AreEqual("\u1EA1\u0301", TextFormatters.NormalizeText("a\u0301\u0323", nfc: true));
    }

    // ---- Plain text (section 6.7) ----

    [TestMethod]
    public void PlainText_SeparatesSlidesByAFormFeed_AndPutsEachPartUnderItsHeading()
    {
        PresentationText deck = Deck(
            Block(1, text: "Title\nBody", notes: "Say hi", comments: "Ada: ok\n  Bob: yes", master: "Footer", layout: "Logo"),
            Block(2, text: "Second"),
            Block(3),
            Block(4, notes: "N"));

        string expected =
            "Title\nBody\n--- notes ---\nSay hi\n--- comments ---\nAda: ok\n  Bob: yes\n--- master ---\nFooter\n--- layout ---\nLogo"
            + "\u000C" + "Second"
            + "\u000C"
            + "\u000C" + "--- notes ---\nN";
        Assert.AreEqual(expected, deck.ToPlainText());
    }

    [TestMethod]
    public void PlainText_LeavesOutEveryEmptyHeading_AndHasNoTrailingLineBreak()
    {
        PresentationText deck = Deck(Block(1, text: "Only", comments: "Ada: c"));

        Assert.AreEqual("Only\n--- comments ---\nAda: c", deck.ToPlainText());
    }

    [TestMethod]
    public void PlainText_OfNoSlides_IsEmpty()
    {
        Assert.AreEqual(string.Empty, Deck().ToPlainText());
    }

    [TestMethod]
    public void PlainText_IncludesHiddenSlides_AndAnEmptySlideIsAnEmptyBlock()
    {
        PresentationText deck = Deck(Block(1, hidden: true, text: "h"), Block(2));

        Assert.AreEqual("h\u000C", deck.ToPlainText());
    }

    // ---- Markdown (section 6.7) ----

    [TestMethod]
    public void Markdown_HasAHeadingPerSlide_ParagraphsABlockQuoteForNotesAndABulletListForComments()
    {
        PresentationText deck = Deck(
            Block(3, text: "First line\nSecond line", notes: "Note one\nNote two", comments: "Ada: top\n  Bob: reply\n    Cy: deep\nDi: next", master: "Footer", layout: "Logo"),
            Block(4));

        string expected =
            "## Slide 3"
            + "\n\nFirst line"
            + "\n\nSecond line"
            + "\n\n> Note one\n>\n> Note two"
            + "\n\n- Ada: top\n  - Bob: reply\n    - Cy: deep\n- Di: next"
            + "\n\n## Slide 4";
        Assert.AreEqual(expected, deck.ToMarkdown());
    }

    [TestMethod]
    public void Markdown_OfNoSlides_IsEmpty()
    {
        Assert.AreEqual(string.Empty, Deck().ToMarkdown());
    }

    [TestMethod]
    public void Markdown_DropsEmptyLinesAndTheIndentOfTextLines()
    {
        PresentationText deck = Deck(Block(1, text: "    indented\n\n   \n\tTabbed"));

        Assert.AreEqual("## Slide 1\n\nindented\n\nTabbed", deck.ToMarkdown());
    }

    [TestMethod]
    public void Markdown_EscapesWhatMarkdownWouldReadAsMarkup()
    {
        PresentationText deck = Deck(Block(
            1,
            text: "Hello *world* and _you_\n# not a heading\n1. not a list\n3.14 stays\n- not a bullet\n+ nor this\n> nor a quote\nR&D & &amp; <b>x</b> `code` [a](b) ~~s~~ back\\slash",
            notes: "# quoted heading",
            comments: "Ada: > a quote"));

        string expected =
            "## Slide 1"
            + "\n\nHello \\*world\\* and \\_you\\_"
            + "\n\n\\# not a heading"
            + "\n\n1\\. not a list"
            + "\n\n3.14 stays"
            + "\n\n\\- not a bullet"
            + "\n\n\\+ nor this"
            + "\n\n\\> nor a quote"
            + "\n\nR\\&D & \\&amp; \\<b\\>x\\</b\\> \\`code\\` \\[a\\](b) \\~\\~s\\~\\~ back\\\\slash"
            + "\n\n> \\# quoted heading"
            + "\n\n- Ada: \\> a quote";
        Assert.AreEqual(expected, deck.ToMarkdown());
    }

    [TestMethod]
    public void Markdown_NumbersTheSlidesWithTheirNumbers_NotTheirPosition()
    {
        PresentationText deck = Deck(Block(7), Block(9));

        Assert.AreEqual("## Slide 7\n\n## Slide 9", deck.ToMarkdown());
    }

    // ---- JSON (section 6.7) ----

    [TestMethod]
    public void Json_IsACompactArrayOfTheSlideRecords_InSlideOrder()
    {
        PresentationText deck = Deck(
            new SlideText(0, 1, 256, false, "a\nb", string.Empty, string.Empty, string.Empty, string.Empty, NoHash),
            new SlideText(1, 2, 257, true, "t", "m", "l", "n", "Ada: c", "ab" + new string('0', 62)));

        string expected =
            "[{\"index\":0,\"number\":1,\"slideId\":256,\"hidden\":false,\"text\":\"a\\nb\",\"masterText\":\"\",\"layoutText\":\"\",\"notesText\":\"\",\"commentsText\":\"\",\"contentHash\":\"" + NoHash + "\"},"
            + "{\"index\":1,\"number\":2,\"slideId\":257,\"hidden\":true,\"text\":\"t\",\"masterText\":\"m\",\"layoutText\":\"l\",\"notesText\":\"n\",\"commentsText\":\"Ada: c\",\"contentHash\":\"ab" + new string('0', 62) + "\"}]";
        Assert.AreEqual(expected, deck.ToJson());
    }

    [TestMethod]
    public void Json_OfNoSlides_IsAnEmptyArray()
    {
        Assert.AreEqual("[]", Deck().ToJson());
    }

    [TestMethod]
    public void Json_RoundTripsEveryCharacterOfTheTexts()
    {
        const string Tricky = "quote \" back \\ slash / lt < gt > amp & apos ' plus + tab \t lf \n bell \u0007 \u00E9 \u65E5\u672C\u8A9E \U0001F600 \u2028 \u2029 end";
        PresentationText deck = Deck(Block(1, text: Tricky, notes: Tricky, comments: Tricky, master: Tricky, layout: Tricky));

        string json = deck.ToJson();

        using var document = JsonDocument.Parse(json);
        JsonElement slide = document.RootElement[0];
        foreach (string name in new[] { "text", "notesText", "commentsText", "masterText", "layoutText" })
        {
            Assert.AreEqual(Tricky, slide.GetProperty(name).GetString(), name);
        }

        Assert.IsFalse(json.Contains('<', StringComparison.Ordinal) || json.Contains('>', StringComparison.Ordinal) || json.Contains('&', StringComparison.Ordinal), "Markup characters are escaped.");
    }

    [TestMethod]
    public void Json_ReplacesAnUnpairedSurrogateByTheReplacementCharacter_AndKeepsPairs()
    {
        PresentationText deck = Deck(Block(1, text: "a\uD800b \uDC00 \U0001F600 c\uD83D"));

        using var document = JsonDocument.Parse(deck.ToJson());

        Assert.AreEqual("a\uFFFDb \uFFFD \U0001F600 c\uFFFD", document.RootElement[0].GetProperty("text").GetString());
    }

    [TestMethod]
    public void Json_ValidatesAgainstThePublishedSchema()
    {
        PresentationText empty = Deck();
        PresentationText full = Deck(
            new SlideText(0, 1, 0, false, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, new string('a', 64)),
            new SlideText(1, 2, uint.MaxValue, true, "Line\nLine \"two\"", "m", "l", "n", "Ada: c\n  Bob: r", "0123456789abcdef" + new string('f', 48)),
            new SlideText(2, -3, 256, false, "\u65E5\u672C", "m", "l", "n", string.Empty, NoHash));

        Assert.AreEqual(0, Validate(empty.ToJson()).Count);
        IReadOnlyList<string> errors = Validate(full.ToJson());
        Assert.AreEqual(0, errors.Count, string.Join("; ", errors));
    }

    [TestMethod]
    public void Json_OfAnExtractedPresentation_ValidatesAgainstThePublishedSchema()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide first = TraversalDeck.AddSlide(presentation);
        _ = TraversalDeck.AddSlide(presentation, hidden: true);
        _ = TraversalDeck.AddShape(first, "A");
        var sources = new TraversalSources(static _ => null, shape => shape.Name == "A" ? new[] { Lines("Hello  ", "world  ") } : null);

        var text = PresentationText.ExtractWith(presentation, new TextExtractionOptions(), sources);

        IReadOnlyList<string> errors = Validate(text.ToJson());
        Assert.AreEqual(0, errors.Count, string.Join("; ", errors));
        using var document = JsonDocument.Parse(text.ToJson());
        Assert.AreEqual(2, document.RootElement.GetArrayLength());
        Assert.AreEqual("Hello\nworld", document.RootElement[0].GetProperty("text").GetString());
        Assert.IsTrue(document.RootElement[1].GetProperty("hidden").GetBoolean());
    }

    [TestMethod]
    public void TheSchemaValidator_RejectsDocumentsThatBreakTheSchema()
    {
        const string Good = "{\"index\":0,\"number\":1,\"slideId\":256,\"hidden\":false,\"text\":\"\",\"masterText\":\"\",\"layoutText\":\"\",\"notesText\":\"\",\"commentsText\":\"\",\"contentHash\":\"0000000000000000000000000000000000000000000000000000000000000000\"}";
        Assert.AreEqual(0, Validate("[" + Good + "]").Count);

        Assert.AreNotEqual(0, Validate(Good).Count, "Not an array.");
        Assert.AreNotEqual(0, Validate("[" + Good.Replace("\"hidden\":false,", string.Empty, StringComparison.Ordinal) + "]").Count, "Missing property.");
        Assert.AreNotEqual(0, Validate("[" + Good.Replace("}", ",\"extra\":1}", StringComparison.Ordinal) + "]").Count, "Extra property.");
        Assert.AreNotEqual(0, Validate("[" + Good.Replace("\"hidden\":false", "\"hidden\":\"no\"", StringComparison.Ordinal) + "]").Count, "Wrong type.");
        Assert.AreNotEqual(0, Validate("[" + Good.Replace("\"index\":0", "\"index\":-1", StringComparison.Ordinal) + "]").Count, "Below the minimum.");
        Assert.AreNotEqual(0, Validate("[" + Good.Replace("\"slideId\":256", "\"slideId\":4294967296", StringComparison.Ordinal) + "]").Count, "Above the maximum.");
        Assert.AreNotEqual(0, Validate("[" + Good.Replace("\"index\":0", "\"index\":0.5", StringComparison.Ordinal) + "]").Count, "Not an integer.");
        Assert.AreNotEqual(0, Validate("[" + Good.Replace(new string('0', 64), "ABCDEF" + new string('0', 58), StringComparison.Ordinal) + "]").Count, "Uppercase hash.");
        Assert.AreNotEqual(0, Validate("[" + Good.Replace(new string('0', 64), new string('0', 63), StringComparison.Ordinal) + "]").Count, "Short hash.");
    }

    // ---- Determinism (FR-LOW-128) ----

    [TestMethod]
    public void TheThreeForms_AreDeterministic_AndIndependentOfTheCurrentCulture()
    {
        PresentationText deck = Deck(Block(12345, text: "a\nb", notes: "n", comments: "Ada: c", master: "m", layout: "l"));
        string plain = deck.ToPlainText();
        string markdown = deck.ToMarkdown();
        string json = deck.ToJson();

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = OtherCulture();
            Assert.AreEqual(plain, deck.ToPlainText());
            Assert.AreEqual(markdown, deck.ToMarkdown());
            Assert.AreEqual(json, deck.ToJson());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        Assert.AreEqual(plain, deck.ToPlainText());
        Assert.AreEqual(markdown, deck.ToMarkdown());
        Assert.AreEqual(json, deck.ToJson());
        Assert.IsTrue(markdown.StartsWith("## Slide 12345", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheThreeForms_NeverContainACarriageReturn()
    {
        SlideText extracted = ExtractOne([Lines("a", "b", "c", "d"), Para("e ")]) with { CommentsText = TextFormatters.NormalizeText("x\r\n  y\r", nfc: false) };
        PresentationText deck = Deck(extracted with { NotesText = TextFormatters.NormalizeText("n\u000Bm\r", nfc: false) });

        Assert.IsFalse(deck.ToPlainText().Contains('\r', StringComparison.Ordinal));
        Assert.IsFalse(deck.ToMarkdown().Contains('\r', StringComparison.Ordinal));
        Assert.IsFalse(deck.ToJson().Contains('\r', StringComparison.Ordinal));
        Assert.AreEqual("a\nb\nc\nd\ne\n--- notes ---\nn\nm\n--- comments ---\nx\n  y", deck.ToPlainText());
    }
}
