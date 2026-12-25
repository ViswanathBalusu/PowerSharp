// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Enhancements;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization;

/// <summary>
/// The XLIFF 2.1 writer (T40.19.03, FR-ENH-140, FR-ENH-145): the root and its attributes, the source language, the groups, units,
/// inline codes and original data, the bytes and their determinism, and the failures. The expected documents are written out by hand
/// from the XLIFF 2.1 core specification, not produced by the writer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-140")]
[Requirement("FR-ENH-145")]
public sealed class XliffWriterTests
{
    private const string Ns = "urn:oasis:names:tc:xliff:document:2.0";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n";

    private static readonly Guid s_seed = new("8d3f60a1-2b74-4c19-95e8-d07a1c6b3f52");

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Slide AddSlide(Presentation presentation, uint id)
    {
        var slide = new Slide(presentation) { PageId = id };
        Assert.IsTrue(presentation.PageIds.TryReserve(PageKind.Slide, id), "The test gives each slide of a deck its own ID.");
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    // A text shape on a page whose paragraphs are the given texts; null adds no run to the paragraph.
    private static TextShape AddText(SlideBase page, params string[] paragraphs)
    {
        var shape = new TextShape();
        page.Shapes.Shapes.Add(shape);
        TextBody body = shape.EnsureTextBody();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
            if (paragraphs[i].Length > 0)
            {
                _ = paragraph.AppendRun(paragraphs[i]);
            }
        }

        return shape;
    }

    private static byte[] Export(Presentation deck, XliffOptions? options = null)
    {
        using var stream = new MemoryStream();
        deck.ExportXliff(stream, options ?? XliffOptions.Default);
        return stream.ToArray();
    }

    private static string ExportText(Presentation deck, XliffOptions? options = null)
    {
        return Encoding.UTF8.GetString(Export(deck, options));
    }

    private static string Id(Shape shape)
    {
        return shape.Id.ToString(CultureInfo.InvariantCulture);
    }

    private static XElement Root(string xliff)
    {
        return XDocument.Parse(xliff).Root!;
    }

    // A deck with a formatted paragraph, a break, a field, a comment and alternative text on two slides.
    private static (Presentation Deck, TextShape First, TextShape Second, TextField Field) BuildFixture()
    {
        Presentation deck = NewPresentation();
        Slide one = AddSlide(deck, 256);
        TextShape first = AddText(one, string.Empty, "Hello ");
        Paragraph heading = first.TextBody!.Paragraphs[0];
        _ = heading.AppendRun("Agenda", new RunProperties { Language = "en-US" });
        Paragraph body = first.TextBody.Paragraphs[1];
        _ = body.AppendRun("bold", new RunProperties { Bold = true });
        _ = body.AppendRun(" & <x>");
        _ = body.AppendLineBreak();
        _ = body.AppendRun("end");
        TextField field = body.AppendField(FieldType.SlideNumber);
        field.CachedText = "3";

        Slide two = AddSlide(deck, 257);
        TextShape second = AddText(two, "Revenue");
        second.AltTextTitle = "Chart";
        second.AltText = "A chart of revenue";
        CommentAuthor author = deck.CommentAuthors.Add("Ada", "A");
        _ = two.Comments.Add(author, "Please check");
        return (deck, first, second, field);
    }

    // ------------------------------------------------------------------ the document

    [TestMethod]
    public void Export_FixtureDeckGivesTheDocumentAnXliffToolExpects()
    {
        (Presentation deck, TextShape first, TextShape second, TextField field) = BuildFixture();
        string guid = field.Id.ToString("D", CultureInfo.InvariantCulture);

        string xliff = ExportText(deck, new XliffOptions { TargetLanguage = "de-DE" });

        string expected = Declaration
            + "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en-US\" trgLang=\"de-DE\">"
            + "<file id=\"f1\" xml:space=\"preserve\">"
            + "<group id=\"s256\" type=\"ps:slide\">"
            + "<unit id=\"s256-sh" + Id(first) + "-p0\"><segment><source>Agenda</source></segment></unit>"
            + "<unit id=\"s256-sh" + Id(first) + "-p1\">"
            + "<originalData><data id=\"d1\">rPr;b=1</data>"
            + "<data id=\"d2\">fld;type=slidenum;guid=" + guid + ";text=3;para=1;item=5</data></originalData>"
            + "<segment><source>Hello <pc id=\"1\" type=\"fmt\" subType=\"xlf:b\" dataRefStart=\"d1\">bold</pc> &amp; &lt;x&gt;"
            + "<ph id=\"2\" type=\"fmt\" subType=\"xlf:lb\" canDelete=\"no\" disp=\"line break\" />end"
            + "<ph id=\"3\" type=\"other\" subType=\"ps:slide-number\" canCopy=\"no\" canDelete=\"no\" dataRef=\"d2\" equiv=\"3\" disp=\"slide number\" />"
            + "</source></segment></unit>"
            + "</group>"
            + "<group id=\"s257\" type=\"ps:slide\">"
            + "<unit id=\"s257-sh" + Id(second) + "-p0\"><segment><source>Revenue</source></segment></unit>"
            + "<group id=\"s257-comments\" type=\"ps:comments\">"
            + "<unit id=\"s257-cm0\"><segment><source>Please check</source></segment></unit>"
            + "</group>"
            + "<group id=\"s257-alt\" type=\"ps:alt-text\">"
            + "<unit id=\"s257-sh" + Id(second) + "-alttitle\"><segment><source>Chart</source></segment></unit>"
            + "<unit id=\"s257-sh" + Id(second) + "-alt\"><segment><source>A chart of revenue</source></segment></unit>"
            + "</group>"
            + "</group>"
            + "</file></xliff>";
        Assert.AreEqual(expected, xliff);
    }

    [TestMethod]
    public void Export_RootHasTheCoreNamespaceVersionAndOneFile()
    {
        (Presentation deck, _, _, _) = BuildFixture();

        XElement root = Root(ExportText(deck));

        Assert.AreEqual(XName.Get("xliff", Ns), root.Name);
        Assert.AreEqual("2.1", (string?)root.Attribute("version"));
        Assert.AreEqual("en-US", (string?)root.Attribute("srcLang"));
        Assert.IsNull(root.Attribute("trgLang"), "Without a target language the file declares none.");
        XElement file = root.Elements().Single();
        Assert.AreEqual(XName.Get("file", Ns), file.Name);
        Assert.AreEqual("preserve", (string?)file.Attribute(XNamespace.Xml + "space"));
        Assert.IsFalse(file.Descendants(XName.Get("target", Ns)).Any(), "The export has sources only.");
    }

    [TestMethod]
    public void Export_EveryCodeReferenceResolvesAndIDsAreUnique()
    {
        (Presentation deck, _, _, _) = BuildFixture();
        Slide extra = AddSlide(deck, 258);
        Paragraph paragraph = AddText(extra, string.Empty).TextBody!.Paragraphs[0];
        var link = Hyperlink.ToUrl("https://example.com/a");
        _ = paragraph.AppendRun("See ");
        _ = paragraph.AppendRun("the ", new RunProperties { ClickHyperlink = link });
        _ = paragraph.AppendRun("docs", new RunProperties { ClickHyperlink = link, Bold = true });

        XElement root = Root(ExportText(deck));

        var unit = XName.Get("unit", Ns);
        var group = XName.Get("group", Ns);
        string[] ids = [.. root.Descendants().Where(e => e.Name == unit || e.Name == group).Select(static e => (string)e.Attribute("id")!)];
        Assert.AreEqual(ids.Length, ids.Distinct(StringComparer.Ordinal).Count(), "Unit and group IDs are unique in the file.");
        foreach (XElement u in root.Descendants(unit))
        {
            string[] dataIds = [.. u.Elements(XName.Get("originalData", Ns)).Elements(XName.Get("data", Ns)).Select(static d => (string)d.Attribute("id")!)];
            Assert.AreEqual(dataIds.Length, dataIds.Distinct(StringComparer.Ordinal).Count());
            XElement[] codes = [.. u.Descendants().Where(static e => e.Name.LocalName is "pc" or "ph")];
            string[] codeIds = [.. codes.Select(static c => (string)c.Attribute("id")!)];
            Assert.AreEqual(codeIds.Length, codeIds.Distinct(StringComparer.Ordinal).Count(), "Code IDs are unique in the unit.");
            foreach (XElement code in codes)
            {
                string? reference = (string?)code.Attribute("dataRef") ?? (string?)code.Attribute("dataRefStart");
                if (reference is not null)
                {
                    CollectionAssert.Contains(dataIds, reference, "A data reference points at an entry of the unit.");
                }
            }
        }
    }

    [TestMethod]
    public void Export_HyperlinkAndNestedSpanAreNestedPairedCodes()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 256);
        TextShape shape = AddText(slide, string.Empty);
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        var link = Hyperlink.ToUrl("https://example.com/a");
        _ = paragraph.AppendRun("See ");
        _ = paragraph.AppendRun("the ", new RunProperties { ClickHyperlink = link });
        _ = paragraph.AppendRun("docs", new RunProperties { ClickHyperlink = link, Bold = true });

        string xliff = ExportText(deck);

        string expected = Declaration
            + "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en\">"
            + "<file id=\"f1\" xml:space=\"preserve\"><group id=\"s256\" type=\"ps:slide\">"
            + "<unit id=\"s256-sh" + Id(shape) + "-p0\">"
            + "<originalData><data id=\"d1\">hlink;action=Url;url=https://example.com/a</data><data id=\"d2\">rPr;b=1</data></originalData>"
            + "<segment><source>See <pc id=\"1\" type=\"link\" dataRefStart=\"d1\">the "
            + "<pc id=\"2\" type=\"fmt\" subType=\"xlf:b\" dataRefStart=\"d2\">docs</pc></pc></source></segment>"
            + "</unit></group></file></xliff>";
        Assert.AreEqual(expected, xliff);
    }

    [TestMethod]
    public void Export_ShapeGranularityWritesOneUnitWithParagraphBreakCodes()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 256);
        TextShape shape = AddText(slide, "One", string.Empty, "Two");

        string xliff = ExportText(deck, new XliffOptions { Granularity = XliffGranularity.Shape });

        string expected = Declaration
            + "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en\">"
            + "<file id=\"f1\" xml:space=\"preserve\"><group id=\"s256\" type=\"ps:slide\">"
            + "<unit id=\"s256-sh" + Id(shape) + "\"><segment><source>One"
            + "<ph id=\"1\" type=\"other\" subType=\"ps:paragraph\" canCopy=\"no\" canDelete=\"no\" canReorder=\"no\" disp=\"paragraph break\" />"
            + "Two</source></segment></unit></group></file></xliff>";
        Assert.AreEqual(expected, xliff);
    }

    [TestMethod]
    public void Export_NotesAndTheOptionsThatTurnGroupsOff()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        _ = AddText(slide, "Body");
        var notes = new NotesSlide(deck);
        TextShape note = AddText(notes, "Speaker note");

        using var all = new MemoryStream();
        XliffWriter.Write(deck, all, XliffOptions.Default, s => s == slide ? notes : null);
        using var off = new MemoryStream();
        XliffWriter.Write(deck, off, new XliffOptions { IncludeNotes = false }, s => s == slide ? notes : null);

        XElement withNotes = Root(Encoding.UTF8.GetString(all.ToArray()));
        XElement group = withNotes.Descendants(XName.Get("group", Ns)).Single(static g => (string?)g.Attribute("id") == "s257-notes");
        Assert.AreEqual("ps:notes", (string?)group.Attribute("type"));
        Assert.AreEqual("s257-notes-sh" + Id(note) + "-p0", (string?)group.Elements().Single().Attribute("id"));
        Assert.AreEqual("Speaker note", group.Descendants(XName.Get("source", Ns)).Single().Value);
        Assert.IsFalse(Encoding.UTF8.GetString(off.ToArray()).Contains("s257-notes", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Export_DeckWithoutTextGivesAFileWithAnEmptyGroup()
    {
        Presentation deck = NewPresentation();
        _ = AddSlide(deck, 256);

        string xliff = ExportText(deck);

        Assert.AreEqual(
            Declaration + "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en\"><file id=\"f1\" xml:space=\"preserve\"><group id=\"empty\" /></file></xliff>",
            xliff);
    }

    // ------------------------------------------------------------------ bytes

    [TestMethod]
    public void Bytes_AreUtf8WithoutBomAndTwoExportsAreIdentical()
    {
        (Presentation deck, _, _, _) = BuildFixture();

        byte[] first = Export(deck);
        byte[] second = Export(deck);

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreEqual("<?xml"u8.ToArray(), first[..5], "No byte order mark.");
        CollectionAssert.AreEqual(Export(BuildFixture().Deck), first, "A deck built again from the same input gives the same bytes.");
    }

    [TestMethod]
    public void Text_NonAsciiAndSurrogatePairsSurviveAsUtf8()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 256);
        _ = AddText(slide, "Größe \u65E5\u672C\u8A9E \U0001F600");

        byte[] bytes = Export(deck);

        string value = Root(Encoding.UTF8.GetString(bytes)).Descendants(XName.Get("source", Ns)).Single().Value;
        Assert.AreEqual("Größe \u65E5\u672C\u8A9E \U0001F600", value);
        Assert.IsTrue(bytes.AsSpan().IndexOf("\u65E5"u8) >= 0, "The characters are written as UTF-8, not as references.");
    }

    [TestMethod]
    public void Text_ForbiddenCharactersAreCodePointElementsAndAnUnpairedSurrogateIsReplaced()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 256);
        TextShape shape = AddText(slide, "Body");
        shape.AltText = "a\u0001b\uFFFEc\uD800d\tf";

        string xliff = ExportText(deck);

        Assert.Contains("<source>a<cp hex=\"0001\" />b<cp hex=\"FFFE\" />c\uFFFDd\tf</source>", xliff);
        XElement source = Root(xliff).Descendants(XName.Get("source", Ns)).Last();
        Assert.AreEqual(2, source.Elements(XName.Get("cp", Ns)).Count());
    }

    // ------------------------------------------------------------------ languages

    [TestMethod]
    public void SourceLanguage_OptionWinsOverTheRunsAndTargetIsWrittenAfterIt()
    {
        (Presentation deck, _, _, _) = BuildFixture();

        string xliff = ExportText(deck, new XliffOptions { SourceLanguage = "fr-CA", TargetLanguage = "ja" });

        Assert.Contains("version=\"2.1\" srcLang=\"fr-CA\" trgLang=\"ja\">", xliff);
    }

    [TestMethod]
    public void SourceLanguage_IsTheTagWithMostCharactersCountedWithoutCase()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 256);
        TextShape shape = AddText(slide, string.Empty, string.Empty);
        _ = shape.TextBody!.Paragraphs[0].AppendRun("Hello", new RunProperties { Language = "EN-us" });
        _ = shape.TextBody.Paragraphs[0].AppendRun("World", new RunProperties { Language = "en-US" });
        _ = shape.TextBody.Paragraphs[1].AppendRun("Hallo!", new RunProperties { Language = "de-DE" });

        // 10 characters of en-US in two spellings beat 6 of de-DE; the first spelling is kept.
        Assert.AreEqual("EN-us", (string?)Root(ExportText(deck)).Attribute("srcLang"));
    }

    [TestMethod]
    public void SourceLanguage_TieGoesToTheTagThatSortsFirst()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 256);
        TextShape shape = AddText(slide, string.Empty, string.Empty);
        _ = shape.TextBody!.Paragraphs[0].AppendRun("Hello", new RunProperties { Language = "en-US" });
        _ = shape.TextBody.Paragraphs[1].AppendRun("Hallo", new RunProperties { Language = "de-DE" });

        Assert.AreEqual("de-DE", (string?)Root(ExportText(deck)).Attribute("srcLang"));
    }

    [TestMethod]
    public void SourceLanguage_FallsBackToTheCorePropertiesThenToEnglish()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 256);
        _ = AddText(slide, "Hallo");

        Assert.AreEqual("en", (string?)Root(ExportText(deck)).Attribute("srcLang"));

        deck.Properties.Core.Language = "fr-FR";
        Assert.AreEqual("fr-FR", (string?)Root(ExportText(deck)).Attribute("srcLang"));

        deck.Properties.Core.Language = "not a tag";
        Assert.AreEqual("en", (string?)Root(ExportText(deck)).Attribute("srcLang"), "A tag that is not well formed is not used.");
    }

    [TestMethod]
    public void SourceLanguage_RunsThatAreNotExportedDoNotCount()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 256);
        TextShape shape = AddText(slide, string.Empty, string.Empty);
        _ = shape.TextBody!.Paragraphs[0].AppendRun("Hi", new RunProperties { Language = "en-US" });

        // A paragraph that only holds white space is skipped, so its long run does not decide.
        _ = shape.TextBody.Paragraphs[1].AppendRun("                ", new RunProperties { Language = "de-DE" });

        Assert.AreEqual("en-US", (string?)Root(ExportText(deck)).Attribute("srcLang"));
    }

    [TestMethod]
    public void Languages_ATagThatIsNotWellFormedIsRejected()
    {
        (Presentation deck, _, _, _) = BuildFixture();
        using var stream = new MemoryStream();

        // The options record accepts any non-blank text, so the writer checks the syntax.
        ArgumentException source = Assert.Throws<ArgumentException>(() => deck.ExportXliff(stream, new XliffOptions { SourceLanguage = "en_US" }));
        ArgumentException target = Assert.Throws<ArgumentException>(() => deck.ExportXliff(stream, new XliffOptions { TargetLanguage = "0409" }));

        Assert.AreEqual("options", source.ParamName);
        Assert.AreEqual("options", target.ParamName);
        Assert.AreEqual(0, stream.Length, "Nothing is written.");
    }

    // ------------------------------------------------------------------ failures

    [TestMethod]
    public void Arguments_NullAndUnwritableAreRejected()
    {
        (Presentation deck, _, _, _) = BuildFixture();
        using var readOnly = new MemoryStream(new byte[16], writable: false);
        using var ok = new MemoryStream();

        _ = Assert.Throws<ArgumentNullException>(() => XliffExtensions.ExportXliff(null!, ok, XliffOptions.Default));
        _ = Assert.Throws<ArgumentNullException>(() => deck.ExportXliff(null!, XliffOptions.Default));
        _ = Assert.Throws<ArgumentNullException>(() => deck.ExportXliff(ok, null!));
        ArgumentException unwritable = Assert.Throws<ArgumentException>(() => deck.ExportXliff(readOnly, XliffOptions.Default));
        Assert.AreEqual("output", unwritable.ParamName);
    }

    [TestMethod]
    public void Limits_UnitCountAndNestingStopTheExportBeforeAnyByteIsWritten()
    {
        (Presentation deck, _, _, _) = BuildFixture();
        Paragraph nested = AddText(AddSlide(deck, 258), string.Empty).TextBody!.Paragraphs[0];
        var link = Hyperlink.ToUrl("https://example.com/a");
        _ = nested.AppendRun("the ", new RunProperties { ClickHyperlink = link });
        _ = nested.AppendRun("docs", new RunProperties { ClickHyperlink = link, Bold = true });
        using var units = new MemoryStream();
        using var nesting = new MemoryStream();
        var tooFewUnits = new XliffOptions { Limits = new EnhancementLimits { MaxXliffUnits = 4 } };
        var shallow = new XliffOptions { Limits = new EnhancementLimits { MaxXliffInlineNestingDepth = 1 } };

        ResourceLimitExceededException unitLimit = Assert.Throws<ResourceLimitExceededException>(() => deck.ExportXliff(units, tooFewUnits));
        ResourceLimitExceededException nestingLimit = Assert.Throws<ResourceLimitExceededException>(() => deck.ExportXliff(nesting, shallow));

        Assert.AreEqual("MaxXliffUnits", unitLimit.LimitId.Name);
        Assert.AreEqual("MaxXliffInlineNestingDepth", nestingLimit.LimitId.Name);
        Assert.AreEqual(0, units.Length);
        Assert.AreEqual(0, nesting.Length);
    }

    [TestMethod]
    public void Stream_IsLeftOpenAndAppendedTo()
    {
        (Presentation deck, _, _, _) = BuildFixture();
        using var stream = new MemoryStream();

        deck.ExportXliff(stream, XliffOptions.Default);

        Assert.IsTrue(stream.CanWrite, "The writer does not close the stream.");
        Assert.AreEqual(Export(deck).Length, stream.Length);
    }

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private TextBody? _textBody;

        public override ShapeKind Kind => ShapeKind.TextBox;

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
}
