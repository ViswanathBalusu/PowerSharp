// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Enhancements;
using PowerSharp.Formatting;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization;

/// <summary>
/// The XLIFF import (T40.19.05, FR-ENH-141): matching by ID, rebuilding runs from targets and inline codes, the language and the direction
/// of changed text, the units that are reported and left alone, and the single undoable change. The targets and the expected paragraphs are
/// written by hand; the documents are either written by hand too or an export into which the test puts targets with System.Xml.Linq.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-141")]
public sealed class XliffImporterTests
{
    private const string Bold = "<data id=\"d1\">rPr;b=1</data>";
    private const string BoldAndItalic = "<data id=\"d1\">rPr;b=1</data><data id=\"d2\">rPr;i=1</data>";

    private static readonly XNamespace s_ns = "urn:oasis:names:tc:xliff:document:2.0";
    private static readonly Guid s_seed = new("8d3f60a1-2b74-4c19-95e8-d07a1c6b3f52");

    private static Presentation NewPresentation(bool history = false)
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed, EnableHistory = history });
    }

    private static Slide AddSlide(Presentation presentation, uint id)
    {
        var slide = new Slide(presentation) { PageId = id };
        Assert.IsTrue(presentation.PageIds.TryReserve(PageKind.Slide, id), "The test gives each slide of a deck its own ID.");
        presentation.Slides.AttachLast(slide);
        return slide;
    }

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

    // One slide (ID 256) with one text shape that has the given paragraphs.
    private static (Presentation Deck, TextShape Shape) OneShape(params string[] paragraphs)
    {
        Presentation deck = NewPresentation(history: true);
        return (deck, AddText(AddSlide(deck, 256), paragraphs));
    }

    // The paragraph "Hello <b>bold</b> and <i>italic</i>.", whose spans have the codes 1 and 2.
    private static (Presentation Deck, TextShape Shape) TwoSpans()
    {
        (Presentation deck, TextShape shape) = OneShape("Hello ");
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        _ = paragraph.AppendRun("bold", new RunProperties { Bold = true });
        _ = paragraph.AppendRun(" and ");
        _ = paragraph.AppendRun("italic", new RunProperties { Italic = true });
        _ = paragraph.AppendRun(".");
        return (deck, shape);
    }

    private const string TwoSpansSource =
        "Hello <pc id=\"1\" type=\"fmt\" subType=\"xlf:b\" dataRefStart=\"d1\">bold</pc> and "
        + "<pc id=\"2\" type=\"fmt\" subType=\"xlf:i\" dataRefStart=\"d2\">italic</pc>.";

    private static string UnitId(Shape shape, int paragraph = 0)
    {
        return string.Create(CultureInfo.InvariantCulture, $"s256-sh{shape.Id}-p{paragraph}");
    }

    private static string Document(string units, string? targetLanguage = "de-DE")
    {
        return "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en\""
            + (targetLanguage is null ? string.Empty : " trgLang=\"" + targetLanguage + "\"")
            + "><file id=\"f1\">" + units + "</file></xliff>";
    }

    private static string Unit(string id, string source, string? target, string data = "")
    {
        return "<unit id=\"" + id + "\">" + (data.Length > 0 ? "<originalData>" + data + "</originalData>" : string.Empty)
            + "<segment><source>" + source + "</source>" + (target is null ? string.Empty : "<target>" + target + "</target>") + "</segment></unit>";
    }

    private static XliffImportResult Import(Presentation deck, string xliff, XliffImportOptions? options = null)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xliff));
        return deck.ImportXliff(stream, options);
    }

    private static string Export(Presentation deck, XliffOptions? options = null)
    {
        using var stream = new MemoryStream();
        deck.ExportXliff(stream, options ?? new XliffOptions { TargetLanguage = "de-DE" });
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // Puts a target into every segment: the source with each text between brackets, which is what a pseudo translation does.
    private static string PseudoTranslate(string xliff)
    {
        var document = XDocument.Parse(xliff, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        foreach (XElement source in document.Descendants(s_ns + "source").ToArray())
        {
            var target = new XElement(s_ns + "target", source.Nodes());
            foreach (XText text in target.DescendantNodes().OfType<XText>().ToArray())
            {
                text.Value = "[" + text.Value + "]";
            }

            source.AddAfterSelf(target);
        }

        return document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    // A paragraph as text: the runs as text with their marks (b bold, i italic, the language after @, the address of a link after ->),
    // "/" for a break, "#" and the cached text for a field.
    private static string Show(Paragraph paragraph)
    {
        return string.Join("|", paragraph.Items.Select(static item => item switch
        {
            Run run => run.Text + ShowProperties(run.Properties),
            LineBreak => "/",
            TextField field => "#" + field.CachedText,
            _ => item.GetType().Name,
        }));
    }

    private static string ShowProperties(RunProperties properties)
    {
        string marks = (properties.Bold == true ? "b" : string.Empty) + (properties.Italic == true ? "i" : string.Empty);
        return (marks.Length > 0 ? "{" + marks + "}" : string.Empty)
            + (properties.Language is { } language ? "@" + language : string.Empty)
            + (properties.ClickHyperlink?.Url is { } url ? "->" + url : string.Empty);
    }

    private static string Show(TextShape shape)
    {
        return string.Join("\n", shape.TextBody!.Paragraphs.Select(Show));
    }

    private static void AssertUpdated(XliffImportResult result, int updated)
    {
        Assert.IsEmpty(result.Issues, string.Join("\n", result.Issues.Select(static issue => issue.Message)));
        Assert.AreEqual(updated, result.UpdatedUnitCount);
    }

    private static XliffImportIssue SingleIssue(XliffImportResult result, XliffImportIssueKind kind, string unitId)
    {
        XliffImportIssue issue = Assert.ContainsSingle(result.Issues);
        Assert.AreEqual(kind, issue.Kind, issue.Message);
        Assert.AreEqual(unitId, issue.UnitId);
        Assert.AreEqual("PSA4008", issue.Code.ToString());
        Assert.Contains(unitId, issue.Message);
        return issue;
    }

    // Imports one unit of the TwoSpans paragraph and expects that nothing changes and that the unit is reported.
    private static void AssertTwoSpansRefused(string target, XliffImportIssueKind kind)
    {
        (Presentation deck, TextShape shape) = TwoSpans();
        string before = Show(shape);

        XliffImportResult result = Import(deck, Document(Unit(UnitId(shape), TwoSpansSource, target, BoldAndItalic)));

        XliffImportIssue issue = SingleIssue(result, kind, UnitId(shape));
        Assert.AreSame(shape, issue.Node);
        Assert.AreEqual(0, result.UpdatedUnitCount);
        Assert.AreEqual(before, Show(shape), "A paragraph with a problem stays completely unchanged.");
        Assert.IsNull(shape.TextBody!.Paragraphs[0].Properties.RightToLeft);
    }

    private static string ImportTwoSpans(string target)
    {
        (Presentation deck, TextShape shape) = TwoSpans();
        AssertUpdated(Import(deck, Document(Unit(UnitId(shape), TwoSpansSource, target, BoldAndItalic))), 1);
        return Show(shape);
    }

    // ------------------------------------------------------------------ the round trip

    [TestMethod]
    public void Import_PseudoTargetsOfAnExportChangeTheTextAndKeepTheFormatting()
    {
        Presentation deck = NewPresentation(history: true);
        Slide one = AddSlide(deck, 256);
        TextShape first = AddText(one, "Agenda", "Hello ");
        Paragraph body = first.TextBody!.Paragraphs[1];
        _ = body.AppendRun("bold", new RunProperties { Bold = true });
        _ = body.AppendRun(" & <x>");
        LineBreak lineBreak = body.AppendLineBreak();
        _ = body.AppendRun("see ");
        _ = body.AppendRun("the ", new RunProperties { ClickHyperlink = Hyperlink.ToUrl("https://example.com/a") });
        _ = body.AppendRun("docs", new RunProperties { ClickHyperlink = Hyperlink.ToUrl("https://example.com/a"), Bold = true });
        TextField field = body.AppendField(FieldType.SlideNumber);
        field.CachedText = "3";
        Slide two = AddSlide(deck, 257);
        TextShape second = AddText(two, "Revenue");
        second.AltTextTitle = "Chart";
        second.AltText = "A chart of revenue";
        Comment comment = two.Comments.Add(deck.CommentAuthors.Add("Ada", "A"), "Please check");
        string before = Show(first);

        // The history may hold back the end of the last change until the next one begins; an empty scope records it now.
        deck.History!.BeginChangeSet().Dispose();
        int changeSets = deck.History!.ChangeSets.Count;

        XliffImportResult result = Import(deck, PseudoTranslate(Export(deck)));

        AssertUpdated(result, 6);
        Assert.AreEqual(6, result.UnitCount);
        Assert.AreEqual(0, result.UnchangedUnitCount);
        Assert.AreEqual("de-DE", result.TargetLanguage);
        Assert.AreEqual("[Agenda]@de-DE", Show(first.TextBody.Paragraphs[0]));
        Assert.AreEqual(
            "[Hello ]@de-DE|[bold]{b}@de-DE|[ & <x>]@de-DE|/|[see ]@de-DE|[the ]@de-DE->https://example.com/a|[docs]{b}@de-DE->https://example.com/a|#3",
            Show(body));
        Assert.AreSame(lineBreak, body.Items[3], "Breaks and fields are the nodes they were.");
        Assert.AreSame(field, body.Items[7]);
        Assert.AreEqual("[Revenue]@de-DE", Show(second));
        Assert.AreEqual("[Chart]", second.AltTextTitle);
        Assert.AreEqual("[A chart of revenue]", second.AltText);
        Assert.AreEqual("[Please check]", comment.Text);

        Assert.AreEqual(changeSets + 1, deck.History.ChangeSets.Count, "The import is one change.");
        _ = deck.History.Undo();
        Assert.AreEqual(before, Show(first));
        Assert.AreEqual("Revenue", Show(second));
        Assert.AreEqual("Chart", second.AltTextTitle);
        Assert.AreEqual("A chart of revenue", second.AltText);
        Assert.AreEqual("Please check", comment.Text);
        _ = deck.History.Redo();
        Assert.AreEqual("[Agenda]@de-DE", Show(first.TextBody.Paragraphs[0]));
    }

    [TestMethod]
    public void Import_ShapeGranularityIsRecognisedByTheIDs()
    {
        (Presentation deck, TextShape shape) = OneShape("One", "Two", string.Empty, "Three");
        string xliff = PseudoTranslate(Export(deck, new XliffOptions { TargetLanguage = "de-DE", Granularity = XliffGranularity.Shape }));

        XliffImportResult result = Import(deck, xliff);

        AssertUpdated(result, 1);
        Assert.AreEqual("[One]@de-DE\n[Two]@de-DE\n\n[Three]@de-DE", Show(shape));
    }

    [TestMethod]
    public void Import_ShapeUnitChangesOnlyTheParagraphsThatDiffer()
    {
        (Presentation deck, TextShape shape) = OneShape("One", "Two");
        var document = XDocument.Parse(Export(deck, new XliffOptions { TargetLanguage = "ar", Granularity = XliffGranularity.Shape }), System.Xml.Linq.LoadOptions.PreserveWhitespace);
        XElement source = document.Descendants(s_ns + "source").Single();
        var target = new XElement(s_ns + "target", source.Nodes());
        target.Nodes().OfType<XText>().Last().Value = "Zwei";
        source.AddAfterSelf(target);

        AssertUpdated(Import(deck, document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)), 1);

        Assert.AreEqual("One\nZwei@ar", Show(shape));
        Assert.IsNull(shape.TextBody!.Paragraphs[0].Properties.RightToLeft);
        Assert.IsTrue(shape.TextBody.Paragraphs[1].Properties.RightToLeft);
    }

    [TestMethod]
    public void Import_NotesAreMatchedLikeSlides()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        var notes = new NotesSlide(deck);
        TextShape note = AddText(notes, "Speaker note");
        string id = string.Create(CultureInfo.InvariantCulture, $"s257-notes-sh{note.Id}-p0");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Document(Unit(id, "Speaker note", "Notiz"))));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));

        XliffImportResult result = XliffImporter.Import(deck, stream, XliffImportOptions.Default, scope, s => s == slide ? notes : null);

        AssertUpdated(result, 1);
        Assert.AreEqual("Notiz@de-DE", Show(note));
    }

    [TestMethod]
    public void ExportAndImport_ReachTheNotesOfASlide()
    {
        (Presentation deck, TextShape shape) = OneShape("Body");
        deck.Slides[0].EnsureNotes().Text = "Speaker note";

        AssertUpdated(Import(deck, PseudoTranslate(Export(deck))), 2);

        Assert.AreEqual("[Body]@de-DE", Show(shape));
        Assert.AreEqual("[Speaker note]", deck.Slides[0].Notes!.Text);
    }

    [TestMethod]
    public void Import_RunsThatDifferOnlyInTheirFill_KeepIt()
    {
        (Presentation deck, TextShape shape) = OneShape(string.Empty);
        var red = new SolidFill(ColorSpec.FromSrgb(200, 0, 0));
        var fade = new GradientFill([new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(0, 0, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(255, 255, 255))], null, null, TileFlip.None, null);
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        _ = paragraph.AppendRun("Plain ");
        _ = paragraph.AppendRun("red ", new RunProperties { Fill = red });
        _ = paragraph.AppendRun("fade", new RunProperties { Fill = fade });

        AssertUpdated(Import(deck, PseudoTranslate(Export(deck))), 1);

        CollectionAssert.AreEqual((string[])["[Plain ]", "[red ]", "[fade]"], paragraph.Items.Select(static item => ((Run)item).Text).ToArray());
        CollectionAssert.AreEqual(new Fill?[] { null, red, fade }, paragraph.Items.Select(static item => ((Run)item).Properties.Fill).ToArray());
    }

    [TestMethod]
    public void Import_KeepsPropertiesThatTheOriginalDataCannotHoldAndDropsTheProofingState()
    {
        (Presentation deck, TextShape shape) = OneShape(string.Empty);
        var highlight = ColorSpec.FromSrgb(0x12, 0x34, 0x56);
        _ = shape.TextBody!.Paragraphs[0].AppendRun("Text", new RunProperties { Highlight = highlight, SpellingError = true, Dirty = true, Language = "en-US" });

        AssertUpdated(Import(deck, PseudoTranslate(Export(deck))), 1);

        RunProperties properties = ((Run)Assert.ContainsSingle(shape.TextBody.Paragraphs[0].Items)).Properties;
        Assert.AreEqual(highlight, properties.Highlight);
        Assert.AreEqual("de-DE", properties.Language);
        Assert.IsNull(properties.SpellingError);
        Assert.IsNull(properties.Dirty);
    }

    // ------------------------------------------------------------------ what a translator may do with the codes

    [TestMethod]
    public void Import_ReorderedSpansTakeTheirFormattingWithThem()
    {
        string shown = ImportTwoSpans("<pc id=\"2\" dataRefStart=\"d2\">Kursiv</pc> und <pc id=\"1\" dataRefStart=\"d1\">fett</pc>!");

        Assert.AreEqual("Kursiv{i}@de-DE| und @de-DE|fett{b}@de-DE|!@de-DE", shown);
    }

    [TestMethod]
    public void Import_SpansMayBeDroppedAndCopied()
    {
        string shown = ImportTwoSpans("<pc id=\"1\">a</pc> b <pc id=\"9\" copyOf=\"1\">c</pc>");

        Assert.AreEqual("a{b}@de-DE| b @de-DE|c{b}@de-DE", shown);
    }

    [TestMethod]
    public void Import_StartAndEndCodesStandForASpan()
    {
        string shown = ImportTwoSpans("<sc id=\"1\" dataRef=\"d1\"/>fett<ec startRef=\"1\"/> und <pc id=\"2\">kursiv</pc>");

        Assert.AreEqual("fett{b}@de-DE| und @de-DE|kursiv{i}@de-DE", shown);
    }

    [TestMethod]
    public void Import_AnnotationsAreDroppedAndTheirTextKept()
    {
        string shown = ImportTwoSpans("Hal<mrk id=\"m1\" type=\"term\">lo</mrk> <sm id=\"m2\" type=\"comment\"/>We<em startRef=\"m2\"/>lt<cp hex=\"0021\"/>");

        Assert.AreEqual("Hallo Welt!@de-DE", shown);
    }

    [TestMethod]
    public void Import_SegmentsAreJoinedInTheOrderOfTheirTargets()
    {
        (Presentation deck, TextShape shape) = OneShape("One. Two.");
        string unit = "<unit id=\"" + UnitId(shape) + "\">"
            + "<segment><source>One.</source><target order=\"3\">Eins.</target></segment>"
            + "<ignorable><source> </source></ignorable>"
            + "<segment><source>Two.</source><target order=\"1\">Zwei.</target></segment></unit>";

        AssertUpdated(Import(deck, Document(unit)), 1);

        Assert.AreEqual("Zwei. Eins.@de-DE", Show(shape));
    }

    [TestMethod]
    public void Import_BreakAndFieldMayMoveAndABreakMayBeCopied()
    {
        (Presentation deck, TextShape shape, string source, string data) = BreakAndField();

        string target = "<ph id=\"2\" dataRef=\"d1\"/> a<ph id=\"1\"/>b<ph id=\"7\" copyOf=\"1\"/>c";
        AssertUpdated(Import(deck, Document(Unit(UnitId(shape), source, target, data))), 1);

        Assert.AreEqual("#3| a@de-DE|/|b@de-DE|/|c@de-DE", Show(shape));
    }

    // The paragraph "One<br/>Two<slide number>", whose break has the code 1 and whose field has the code 2.
    private static (Presentation Deck, TextShape Shape, string Source, string Data) BreakAndField()
    {
        (Presentation deck, TextShape shape) = OneShape("One");
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun("Two");
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        field.CachedText = "3";

        // The document was exported when the field still showed 2.
        string data = "<data id=\"d1\">fld;type=slidenum;guid=" + field.Id.ToString("D", CultureInfo.InvariantCulture) + ";text=2;para=0;item=3</data>";
        return (deck, shape, "One<ph id=\"1\" type=\"fmt\" subType=\"xlf:lb\"/>Two<ph id=\"2\" type=\"other\" subType=\"ps:slide-number\" dataRef=\"d1\"/>", data);
    }

    // ------------------------------------------------------------------ what is reported

    [TestMethod]
    [DataRow("<ph id=\"1\"/>Text", DisplayName = "Deleted field")]
    [DataRow("Text<ph id=\"2\"/>", DisplayName = "Deleted line break")]
    [DataRow("a<ph id=\"1\"/>b<ph id=\"2\"/><ph id=\"7\" copyOf=\"2\"/>", DisplayName = "Copied field")]
    public void Import_PlaceholderThatMustStayOrMustNotBeCopiedIsReported(string target)
    {
        (Presentation deck, TextShape shape, string source, string data) = BreakAndField();

        XliffImportResult result = Import(deck, Document(Unit(UnitId(shape), source, target, data)));

        _ = SingleIssue(result, XliffImportIssueKind.MalformedUnit, UnitId(shape));
        Assert.AreEqual("One|/|Two|#3", Show(shape));
    }

    [TestMethod]
    [DataRow("<pc id=\"8\">x</pc>", DisplayName = "Unknown code")]
    [DataRow("<pc id=\"1\">x</pc><pc id=\"1\">y</pc>", DisplayName = "Repeated code")]
    [DataRow("x<ph id=\"1\"/>", DisplayName = "Span as placeholder")]
    [DataRow("<pc id=\"1\" dataRefStart=\"d2\">x</pc>", DisplayName = "Other original data")]
    [DataRow("<pc id=\"1\" dataRefStart=\"d9\">x</pc>", DisplayName = "Unknown original data")]
    [DataRow("<pc id=\"2\" copyOf=\"1\">x</pc>", DisplayName = "Copy with the ID of another code")]
    [DataRow("<pc id=\"9\" copyOf=\"7\">x</pc>", DisplayName = "Copy of nothing")]
    [DataRow("<sc id=\"1\"/>x", DisplayName = "Not closed")]
    [DataRow("x<ec startRef=\"1\"/>", DisplayName = "Not opened")]
    [DataRow("<pc id=\"1\">x<pc id=\"2\">y</pc></pc>", DisplayName = "Format in format")]
    [DataRow("a&#10;b", DisplayName = "Line feed")]
    [DataRow("a&#x2028;b", DisplayName = "Line separator")]
    [DataRow("a<cp hex=\"0007\"/>b", DisplayName = "Control character")]
    public void Import_MalformedTargetIsReportedAndLeavesTheParagraph(string target)
    {
        AssertTwoSpansRefused(target, XliffImportIssueKind.MalformedUnit);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    [DataRow("<pc id=\"1\"> </pc>")]
    public void Import_TargetWithoutTextIsAMissingTarget(string target)
    {
        AssertTwoSpansRefused(target, XliffImportIssueKind.MissingTarget);
    }

    [TestMethod]
    public void Import_MissingTargetIsReportedAndTheOtherUnitsAreApplied()
    {
        (Presentation deck, TextShape shape) = OneShape("One", "Two");

        XliffImportResult result = Import(deck, Document(Unit(UnitId(shape), "One", null) + Unit(UnitId(shape, 1), "Two", "Zwei")));

        _ = SingleIssue(result, XliffImportIssueKind.MissingTarget, UnitId(shape));
        Assert.AreEqual(1, result.UpdatedUnitCount);
        Assert.AreEqual("One\nZwei@de-DE", Show(shape));
    }

    [TestMethod]
    public void Import_UnitWithATargetForOnlySomeSegmentsIsReported()
    {
        (Presentation deck, TextShape shape) = OneShape("One. Two.");
        string unit = "<unit id=\"" + UnitId(shape) + "\"><segment><source>One. </source><target>Eins. </target></segment><segment><source>Two.</source></segment></unit>";

        XliffImportResult result = Import(deck, Document(unit));

        _ = SingleIssue(result, XliffImportIssueKind.MissingTarget, UnitId(shape));
        Assert.AreEqual("One. Two.", Show(shape));
    }

    [TestMethod]
    public void Import_UnitsThatOnlyOneSideHasAreReported()
    {
        (Presentation deck, TextShape shape) = OneShape("One", "Two");
        shape.AltText = "Alternative";

        XliffImportResult result = Import(deck, Document(Unit("s999-sh1-p0", "Gone", "Weg") + Unit(UnitId(shape), "One", "Eins")));

        Assert.HasCount(2, result.Issues, "The alternative text is an optional group and the document has none.");
        Assert.AreEqual(XliffImportIssueKind.UnitNotInDeck, result.Issues[0].Kind);
        Assert.AreEqual("s999-sh1-p0", result.Issues[0].UnitId);
        Assert.IsNull(result.Issues[0].Node);
        Assert.AreEqual(XliffImportIssueKind.UnitNotInDocument, result.Issues[1].Kind);
        Assert.AreEqual(UnitId(shape, 1), result.Issues[1].UnitId);
        Assert.AreSame(shape, result.Issues[1].Node);
        Assert.AreEqual("Eins@de-DE\nTwo", Show(shape));
        Assert.AreEqual(2, result.UnitCount);
    }

    [TestMethod]
    public void Import_SourceThatTheDeckNoLongerHasIsNotOverwritten()
    {
        (Presentation deck, TextShape shape) = OneShape("One");
        string xliff = PseudoTranslate(Export(deck));
        ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Text = "Uno";

        XliffImportResult result = Import(deck, xliff);

        _ = SingleIssue(result, XliffImportIssueKind.SourceChanged, UnitId(shape));
        Assert.AreEqual("Uno", Show(shape));
    }

    [TestMethod]
    public void Import_FormattingThatChangedAfterTheExportIsASourceChange()
    {
        (Presentation deck, TextShape shape) = TwoSpans();
        string xliff = PseudoTranslate(Export(deck));
        Run bold = shape.TextBody!.Paragraphs[0].Runs.Single(static run => run.Text == "bold");
        bold.Properties.Italic = true;
        string before = Show(shape);

        XliffImportResult result = Import(deck, xliff);

        _ = SingleIssue(result, XliffImportIssueKind.SourceChanged, UnitId(shape));
        Assert.AreEqual(before, Show(shape));
    }

    [TestMethod]
    public void Import_TheSameDocumentASecondTimeChangesNothing()
    {
        (Presentation deck, TextShape shape) = OneShape("One");
        string xliff = PseudoTranslate(Export(deck));
        AssertUpdated(Import(deck, xliff), 1);

        _ = SingleIssue(Import(deck, xliff), XliffImportIssueKind.SourceChanged, UnitId(shape));

        Assert.AreEqual("[One]@de-DE", Show(shape));
    }

    [TestMethod]
    public void Import_MovedParagraphBreakLeavesEveryParagraphOfTheUnit()
    {
        (Presentation deck, TextShape shape) = OneShape("One", "Two", "Three");
        string id = string.Create(CultureInfo.InvariantCulture, $"s256-sh{shape.Id}");
        const string Source = "One<ph id=\"1\" type=\"other\" subType=\"ps:paragraph\"/>Two<ph id=\"2\" type=\"other\" subType=\"ps:paragraph\"/>Three";

        XliffImportResult moved = Import(deck, Document(Unit(id, Source, "Eins<ph id=\"2\"/>Zwei<ph id=\"1\"/>Drei")));
        XliffImportResult deleted = Import(deck, Document(Unit(id, Source, "Eins<ph id=\"1\"/>Zwei Drei")));
        XliffImportResult emptied = Import(deck, Document(Unit(id, Source, "Eins<ph id=\"1\"/><ph id=\"2\"/>Drei")));

        _ = SingleIssue(moved, XliffImportIssueKind.MalformedUnit, id);
        _ = SingleIssue(deleted, XliffImportIssueKind.MalformedUnit, id);
        _ = SingleIssue(emptied, XliffImportIssueKind.MissingTarget, id);
        Assert.AreEqual("One\nTwo\nThree", Show(shape));
    }

    [TestMethod]
    public void Import_UnitIDInTwoFilesIsReportedTwiceAndNotApplied()
    {
        (Presentation deck, TextShape shape) = OneShape("One");
        string xliff = Document(Unit(UnitId(shape), "One", "Eins") + "</file><file id=\"f2\">" + Unit(UnitId(shape), "One", "Ein"));

        XliffImportResult result = Import(deck, xliff);

        Assert.HasCount(2, result.Issues);
        Assert.IsTrue(result.Issues.All(static issue => issue.Kind == XliffImportIssueKind.DuplicateUnit));
        Assert.AreEqual("One", Show(shape));
    }

    [TestMethod]
    public void Import_UnitThatIsNotToBeTranslated()
    {
        (Presentation deck, TextShape shape) = OneShape("One", "Two");
        string units = (Unit(UnitId(shape), "One", null) + Unit(UnitId(shape, 1), "Two", "Zwei")).Replace("<unit ", "<unit translate=\"no\" ", StringComparison.Ordinal);

        XliffImportResult result = Import(deck, Document(units));

        _ = SingleIssue(result, XliffImportIssueKind.NotTranslatable, UnitId(shape, 1));
        Assert.AreEqual(1, result.UnchangedUnitCount, "Without a target there is nothing to report.");
        Assert.AreEqual("One\nTwo", Show(shape));
    }

    [TestMethod]
    public void Import_TargetOrderThatIsNoSequenceAndTargetOfAnotherLanguageAreReported()
    {
        (Presentation deck, TextShape shape) = OneShape("One.Two.");
        string Segments(string first, string second)
        {
            return "<unit id=\"" + UnitId(shape) + "\"><segment><source>One.</source><target" + first
                + ">Eins.</target></segment><segment><source>Two.</source><target" + second + ">Zwei.</target></segment></unit>";
        }

        foreach (string unit in new[] { Segments(" order=\"2\"", string.Empty), Segments(" order=\"5\"", string.Empty), Segments(string.Empty, " xml:lang=\"fr\"") })
        {
            _ = SingleIssue(Import(deck, Document(unit)), XliffImportIssueKind.MalformedUnit, UnitId(shape));
        }

        Assert.AreEqual("One.Two.", Show(shape));
        AssertUpdated(Import(deck, Document(Segments(" xml:lang=\"DE-de\"", string.Empty))), 1);
    }

    [TestMethod]
    public void Import_CodeInAnAlternativeTextIsReported()
    {
        (Presentation deck, TextShape shape) = OneShape(string.Empty);
        shape.AltText = "Chart\nof revenue";
        string id = string.Create(CultureInfo.InvariantCulture, $"s256-sh{shape.Id}-alt");

        _ = SingleIssue(Import(deck, Document(Unit(id, "Chart&#10;of revenue", "Bild<ph id=\"1\"/>"))), XliffImportIssueKind.MalformedUnit, id);
        _ = SingleIssue(Import(deck, Document(Unit(id, "Chart&#10;of revenue", "Bild<cp hex=\"0000\"/>"))), XliffImportIssueKind.MalformedUnit, id);
        _ = SingleIssue(Import(deck, Document(Unit(id, "Chart&#10;of revenue", " "))), XliffImportIssueKind.MissingTarget, id);
        Assert.AreEqual("Chart\nof revenue", shape.AltText);

        AssertUpdated(Import(deck, Document(Unit(id, "Chart&#10;of revenue", "Bild&#10;vom Umsatz"))), 1);
        Assert.AreEqual("Bild\nvom Umsatz", shape.AltText);
    }

    // ------------------------------------------------------------------ language and direction

    [TestMethod]
    [DataRow("ar-SA", true)]
    [DataRow("he", true)]
    [DataRow("FA", true)]
    [DataRow("ur-PK", true)]
    [DataRow("az-Arab-IR", true)]
    [DataRow("ar-Latn", false)]
    [DataRow("de-DE", false)]
    public void Import_TranslatedParagraphsGetTheDirectionOfTheLanguage(string language, bool rightToLeft)
    {
        (Presentation deck, TextShape shape) = OneShape("One", "Two");

        AssertUpdated(Import(deck, Document(Unit(UnitId(shape), "One", "X") + Unit(UnitId(shape, 1), "Two", "Two"), language)), 1);

        Assert.AreEqual("X@" + language + "\nTwo", Show(shape), "A target that equals its source changes nothing, not even the language.");
        Assert.AreEqual(rightToLeft ? true : null, shape.TextBody!.Paragraphs[0].Properties.RightToLeft);
        Assert.IsNull(shape.TextBody.Paragraphs[1].Properties.RightToLeft);
    }

    [TestMethod]
    public void Import_SetRtlDirectionOffKeepsTheDirection()
    {
        (Presentation deck, TextShape shape) = OneShape("One");

        AssertUpdated(Import(deck, Document(Unit(UnitId(shape), "One", "X"), "ar"), new XliffImportOptions { SetRtlDirection = false }), 1);

        Assert.IsNull(shape.TextBody!.Paragraphs[0].Properties.RightToLeft);
    }

    [TestMethod]
    [DataRow("ar", true)]
    [DataRow("zh-yue-Hant", false)]
    [DataRow("ar-arz-EG", true)]
    [DataRow("sd-Deva", false)]
    [DataRow("pa-Arab-PK", true)]
    [DataRow("pa-PK", false)]
    [DataRow("ckb-IQ", true)]
    [DataRow("dv-MV", true)]
    [DataRow("yi", true)]
    [DataRow("ff-Adlm", true)]
    [DataRow("de-1996", false)]
    [DataRow("arn", false)]
    [DataRow("en", false)]
    public void RightToLeftLanguages_ScriptDecidesBeforeTheLanguage(string tag, bool expected)
    {
        Assert.AreEqual(expected, RightToLeftLanguages.Contains(tag));
    }

    // ------------------------------------------------------------------ failures of the whole document

    [TestMethod]
    [DataRow(null)]
    [DataRow("not a tag")]
    public void Import_TargetsWithoutAValidTargetLanguageAreRefused(string? language)
    {
        (Presentation deck, TextShape shape) = OneShape("One");

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => Import(deck, Document(Unit(UnitId(shape), "One", "Eins"), language)));

        Assert.AreEqual("PSA4008", exception.Code.ToString());
        Assert.AreEqual("One", Show(shape));
    }

    [TestMethod]
    public void Import_PlainExportReportsEveryUnitAsMissingItsTarget()
    {
        (Presentation deck, TextShape shape) = OneShape("One");

        XliffImportResult result = Import(deck, Export(deck, XliffOptions.Default));

        _ = SingleIssue(result, XliffImportIssueKind.MissingTarget, UnitId(shape));
        Assert.IsNull(result.TargetLanguage);
    }

    [TestMethod]
    public void Import_ErrorInTheLastUnitLeavesTheDeckAndTheHistory()
    {
        (Presentation deck, TextShape shape) = OneShape("One", "Two");
        int changeSets = deck.History!.ChangeSets.Count;
        string xliff = Document(Unit(UnitId(shape), "One", "Eins") + "<unit id=\"x\"><segment/></unit>");

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Import(deck, xliff));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Import(
            deck,
            Document(Unit(UnitId(shape), "One", "Eins") + Unit(UnitId(shape, 1), "Two", "Zwei")),
            new XliffImportOptions { Limits = EnhancementLimits.Default with { MaxXliffUnits = 1 } }));

        Assert.AreEqual("One\nTwo", Show(shape));
        Assert.AreEqual(changeSets, deck.History.ChangeSets.Count);
    }

    [TestMethod]
    public void Import_WithoutAnythingToApplyMakesNoChangeSet()
    {
        (Presentation deck, TextShape shape) = OneShape("One");
        int changeSets = deck.History!.ChangeSets.Count;

        XliffImportResult result = Import(deck, Document(Unit(UnitId(shape), "One", "One")));

        AssertUpdated(result, 0);
        Assert.AreEqual(1, result.UnchangedUnitCount);
        Assert.AreEqual(changeSets, deck.History.ChangeSets.Count);
    }

    [TestMethod]
    public void Import_ReportsARefusedDocumentToTheDiagnosticsOfTheOptions()
    {
        (Presentation deck, _) = OneShape("One");
        var list = new List<Diagnostic>();
        var options = new XliffImportOptions { Diagnostics = new DiagnosticsOptions { Sink = DiagnosticsSinks.Callback(diagnostic => { list.Add(diagnostic); return DiagnosticAction.Continue; }) } };

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Import(deck, "<xliff/>", options));

        Assert.AreEqual("PSA4008", Assert.ContainsSingle(list).Code.ToString());
    }

    [TestMethod]
    public void Arguments_NullUnreadableAndDisposedAreRejected()
    {
        (Presentation deck, _) = OneShape("One");
        using var empty = new MemoryStream();
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        using (var writeOnly = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose))
        {
            Assert.AreEqual("xliff", Assert.ThrowsExactly<ArgumentException>(() => deck.ImportXliff(writeOnly)).ParamName);
        }

        Assert.AreEqual("presentation", Assert.ThrowsExactly<ArgumentNullException>(() => XliffExtensions.ImportXliff(null!, empty)).ParamName);
        Assert.AreEqual("xliff", Assert.ThrowsExactly<ArgumentNullException>(() => deck.ImportXliff(null!)).ParamName);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new XliffImportOptions { Limits = null! });
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new XliffImportOptions { ResourceLimits = null! });
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new XliffImportOptions { Diagnostics = null! });

        deck.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => deck.ImportXliff(empty));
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
