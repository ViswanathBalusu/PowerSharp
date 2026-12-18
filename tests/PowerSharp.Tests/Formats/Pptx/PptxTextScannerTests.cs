// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the text scanner of spec 21 section 6.12 (<see cref="PptxTextScanner"/>, T21.13.01): the order of the slide list, runs, fields and
/// breaks with their shape ID, paragraph index and placeholder type, the notes body, damaged parts, and the same text as an independent
/// description of generated decks. Packages are built with the independent <see cref="OpcBuilder"/>; every expected item is written by hand or
/// computed from the model that generated the XML, never from the scanner.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-262")]
public sealed class PptxTextScannerTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string OdrStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PStrict = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string RStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    // ---- order -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Scan_SlidesFollowTheSlideListNotThePackageOrNames()
    {
        // The files are slide1, slide2, slide3 and the list is rId3, rId1, rId2; the relationships are in yet another order.
        OpcBuilder builder = Deck(
            [("rId3", 300), ("rId1", 100), ("rId2", 200)],
            S("rId2", "slides/slide2.xml", Slide(Text(2, null, "two"))),
            S("rId1", "slides/slide1.xml", Slide(Text(2, null, "one"))),
            S("rId3", "slides/slide3.xml", Slide(Text(2, null, "three"))));

        using Run run = new(builder);
        ScannedText[] items = run.Scan();

        AssertItems(
            items,
            "Run|three|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|one|Slide|1|id=2|body=0|para=0|ph=-",
            "Run|two|Slide|2|id=2|body=0|para=0|ph=-");
        AssertSequence<uint?>(items.Select(static i => i.SlideId), 300u, 100u, 200u);
        AssertSequence(items.Select(static i => i.PartName), "/ppt/slides/slide3.xml", "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml");
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void Scan_ASlideThatTheListDoesNotNameIsNotScanned()
    {
        OpcBuilder builder = Deck(
            [("rId1", 256)],
            S("rId1", "slides/slide1.xml", Slide(Text(2, null, "listed"))),
            S("rId9", "slides/slide2.xml", Slide(Text(2, null, "unlisted"))));

        using Run run = new(builder);

        AssertItems(run.Scan(), "Run|listed|Slide|0|id=2|body=0|para=0|ph=-");
    }

    [TestMethod]
    public void Scan_StopsReadingThePresentationAtTheEndOfTheSlideList()
    {
        // Whatever follows p:sldIdLst is never read, so damage there is not seen.
        OpcBuilder builder = DeckWith(null, "<p:sldSz cx=\"1\" cy=\"1\"><<<broken", [("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(Text(2, null, "x"))));

        using Run run = new(builder);

        AssertItems(run.Scan(), "Run|x|Slide|0|id=2|body=0|para=0|ph=-");
        run.Sink.AssertNone();
    }

    // ---- runs, fields and breaks, with their context -------------------------------------------------------------------------------

    [TestMethod]
    public void Scan_RunsFieldsAndBreaks_AreYieldedInDocumentOrderWithShapeParagraphAndPlaceholder()
    {
        string title = Shape(2, "<p:ph type=\"title\"/>", Body("<a:p><a:r><a:t>Hello </a:t></a:r><a:r><a:rPr b=\"1\"/><a:t>world</a:t></a:r></a:p>"));
        string body = Shape(
            3,
            "<p:ph idx=\"1\"/>",
            Body(
                "<a:p><a:r><a:t>first</a:t></a:r><a:br><a:rPr/></a:br><a:r><a:t>second</a:t></a:r></a:p>"
                + "<a:p><a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr/><a:t>7</a:t></a:fld></a:p>"
                + "<a:p><a:endParaRPr/></a:p>"
                + "<a:p><a:r><a:t>fourth</a:t></a:r></a:p>"));
        string plain = Shape(4, string.Empty, Body("<a:p><a:r><a:t>plain</a:t></a:r></a:p>"));
        string cameo = Shape(5, "<p:ph type=\"cameo\" idx=\"2\"/>", Body("<a:p><a:r><a:t>cameo</a:t></a:r></a:p>"));
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(title + body + plain + cameo)));

        using Run run = new(builder);
        ScannedText[] items = run.Scan();

        AssertItems(
            items,
            "Run|Hello |Slide|0|id=2|body=0|para=0|ph=Title",
            "Run|world|Slide|0|id=2|body=0|para=0|ph=Title",
            "Run|first|Slide|0|id=3|body=0|para=0|ph=Object",
            "LineBreak|\\n|Slide|0|id=3|body=0|para=0|ph=Object",
            "Run|second|Slide|0|id=3|body=0|para=0|ph=Object",
            "Field|7|Slide|0|id=3|body=0|para=1|ph=Object|field=slidenum",
            "Run|fourth|Slide|0|id=3|body=0|para=3|ph=Object",
            "Run|plain|Slide|0|id=4|body=0|para=0|ph=-",
            "Run|cameo|Slide|0|id=5|body=0|para=0|ph=Unknown");
        Assert.AreEqual("title", items[0].PlaceholderToken);
        Assert.IsNull(items[2].PlaceholderToken, "A placeholder without a type attribute has no token.");
        Assert.AreEqual("cameo", items[^1].PlaceholderToken);
        Assert.IsNull(items[7].Placeholder);
        Assert.IsNull(items[7].PlaceholderToken);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void Scan_AnEmptyAndAMissingText_YieldNoRunButAFieldIsKept()
    {
        string shape = Shape(
            2,
            string.Empty,
            Body(
                "<a:p><a:r><a:t/></a:r><a:r><a:t></a:t></a:r><a:r><a:rPr/></a:r></a:p>"
                + "<a:p><a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"datetime1\"/></a:p>"
                + "<a:p><a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\"><a:rPr/></a:fld></a:p>"
                + "<a:p/>"
                + "<a:p><a:r><a:t>last</a:t></a:r></a:p>"));
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(shape)));

        using Run run = new(builder);

        AssertItems(
            run.Scan(),
            "Field||Slide|0|id=2|body=0|para=1|ph=-|field=datetime1",
            "Field||Slide|0|id=2|body=0|para=2|ph=-",
            "Run|last|Slide|0|id=2|body=0|para=4|ph=-");
    }

    [TestMethod]
    public void Scan_WhitespaceInATextIsKeptWhateverXmlSpaceSays()
    {
        string shape = Shape(
            2,
            string.Empty,
            Body(
                "<a:p><a:r><a:t> </a:t></a:r><a:r><a:t>  two  spaces\ttab  </a:t></a:r><a:r><a:t xml:space=\"default\">   </a:t></a:r></a:p>"
                + "<a:p><a:r><a:t xml:space=\"preserve\"> kept </a:t></a:r></a:p>"));
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(shape)));

        using Run run = new(builder);
        ScannedText[] items = run.Scan();

        AssertSequence(items.Select(static i => i.Text), " ", "  two  spaces\ttab  ", "   ", " kept ");
        AssertSequence(items.Select(static i => i.ParagraphIndex), 0, 0, 0, 1);
    }

    [TestMethod]
    public void Scan_EntitiesAndCData_AreResolvedAndJoinedIntoOneText()
    {
        string shape = Shape(2, string.Empty, Body("<a:p><a:r><a:t>a &amp; b &lt;c&gt; &#x41;<![CDATA[ <raw> ]]>end</a:t></a:r></a:p>"));
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(shape)));

        using Run run = new(builder);

        AssertSequence(run.Scan().Select(static i => i.Text), "a & b <c> A <raw> end");
    }

    [TestMethod]
    public void Scan_LineBreakCharactersInAText_BecomeLineBreakItems()
    {
        // CR, LF, CRLF, U+2028 and U+2029 (SR-TXT-125); character references keep the CR, which the XML parser would normalize otherwise.
        string shape = Shape(
            2,
            string.Empty,
            Body(
                "<a:p><a:r><a:t>a&#13;&#10;b&#10;c&#x2028;d&#x2029;e&#13;f</a:t></a:r>"
                + "<a:r><a:t>&#10;lead</a:t></a:r><a:r><a:t>trail&#13;&#10;</a:t></a:r><a:r><a:t>&#10;&#10;</a:t></a:r></a:p>"));
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(shape)));

        using Run run = new(builder);

        AssertItems(
            run.Scan(),
            "Run|a|Slide|0|id=2|body=0|para=0|ph=-",
            "LineBreak|\\n|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|b|Slide|0|id=2|body=0|para=0|ph=-",
            "LineBreak|\\n|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|c|Slide|0|id=2|body=0|para=0|ph=-",
            "LineBreak|\\n|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|d|Slide|0|id=2|body=0|para=0|ph=-",
            "LineBreak|\\n|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|e|Slide|0|id=2|body=0|para=0|ph=-",
            "LineBreak|\\n|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|f|Slide|0|id=2|body=0|para=0|ph=-",
            "LineBreak|\\n|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|lead|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|trail|Slide|0|id=2|body=0|para=0|ph=-",
            "LineBreak|\\n|Slide|0|id=2|body=0|para=0|ph=-",
            "LineBreak|\\n|Slide|0|id=2|body=0|para=0|ph=-",
            "LineBreak|\\n|Slide|0|id=2|body=0|para=0|ph=-");
    }

    [TestMethod]
    public void Scan_AnXstringEscapeInAText_IsNotDecoded()
    {
        // a:t is xsd:string: the text is the characters of the XML, and "_x0041_" is six characters and a letter.
        string shape = Shape(2, string.Empty, Body("<a:p><a:r><a:t>_x0041_</a:t></a:r></a:p>"));
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(shape)));

        using Run run = new(builder);

        AssertSequence(run.Scan().Select(static i => i.Text), "_x0041_");
    }

    // ---- shapes, groups, tables ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Scan_AShapeInAGroup_HasItsOwnIdAndTheGroupHoldsNoText()
    {
        string inner = Shape(11, "<p:ph type=\"body\"/>", Body("<a:p><a:r><a:t>inner</a:t></a:r></a:p>"));
        string innermost = Shape(12, string.Empty, Body("<a:p><a:r><a:t>deep</a:t></a:r></a:p>"));
        string group =
            "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"10\" name=\"g\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + inner
            + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"20\" name=\"g2\"/><p:cNvGrpSpPr/><p:nvPr><p:ph type=\"ftr\"/></p:nvPr></p:nvGrpSpPr><p:grpSpPr/>" + innermost + "</p:grpSp>"
            + "</p:grpSp>";
        string after = Shape(13, string.Empty, Body("<a:p><a:r><a:t>after</a:t></a:r></a:p>"));
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(group + after)));

        using Run run = new(builder);

        // The placeholder of the group (ftr) is not the placeholder of the shape inside it.
        AssertItems(
            run.Scan(),
            "Run|inner|Slide|0|id=11|body=0|para=0|ph=Body",
            "Run|deep|Slide|0|id=12|body=0|para=0|ph=-",
            "Run|after|Slide|0|id=13|body=0|para=0|ph=-");
    }

    [TestMethod]
    public void Scan_ATable_YieldsCellsInDocumentOrderUnderTheGraphicFrame()
    {
        string table =
            "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"6\" name=\"t\"/><p:cNvGraphicFramePr/><p:nvPr><p:ph type=\"tbl\"/></p:nvPr></p:nvGraphicFramePr>"
            + "<p:xfrm/><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr/><a:tblGrid/>"
            + "<a:tr><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>r1c1</a:t></a:r></a:p><a:p><a:r><a:t>r1c1b</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc>"
            + "<a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>r1c2</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc></a:tr>"
            + "<a:tr><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr/></a:p></a:txBody></a:tc>"
            + "<a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>r2c2</a:t></a:r></a:p></a:txBody></a:tc></a:tr>"
            + "</a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(table)));

        using Run run = new(builder);

        AssertItems(
            run.Scan(),
            "Run|r1c1|Slide|0|id=6|body=0|para=0|ph=Table",
            "Run|r1c1b|Slide|0|id=6|body=0|para=1|ph=Table",
            "Run|r1c2|Slide|0|id=6|body=1|para=0|ph=Table",
            "Run|r2c2|Slide|0|id=6|body=3|para=0|ph=Table");
    }

    [TestMethod]
    public void Scan_ShapesWithoutIdOrWithAnIdThatIsNotANumber_HaveNoShapeId()
    {
        string noId = "<p:sp><p:nvSpPr><p:cNvPr name=\"x\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/>" + Body("<a:p><a:r><a:t>no id</a:t></a:r></a:p>") + "</p:sp>";
        string badId = "<p:sp><p:nvSpPr><p:cNvPr id=\"-3\" name=\"x\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/>" + Body("<a:p><a:r><a:t>bad id</a:t></a:r></a:p>") + "</p:sp>";
        string noNv = "<p:sp><p:spPr/>" + Body("<a:p><a:r><a:t>no nv</a:t></a:r></a:p>") + "</p:sp>";
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(noId + badId + noNv)));

        using Run run = new(builder);
        ScannedText[] items = run.Scan();

        AssertSequence(items.Select(static i => i.Text), "no id", "bad id", "no nv");
        Assert.IsTrue(items.All(static i => i.ShapeId is null));
    }

    [TestMethod]
    public void Scan_ShapeIdsAboveInt32_AreKept()
    {
        OpcBuilder builder = Deck([("rId1", 4294967295)], S("rId1", "slides/slide1.xml", Slide(Text(4000000000, null, "big"))));

        using Run run = new(builder);
        ScannedText item = run.Scan().Single();

        Assert.AreEqual(4000000000u, item.ShapeId);
        Assert.AreEqual(4294967295u, item.SlideId);
    }

    [TestMethod]
    public void Scan_TextThatTheSlideDoesNotHold_IsNotYielded()
    {
        // Extension lists, pictures and connectors, and a:t outside a run are not text of the slide.
        string hidden = "<p:extLst><p:ext uri=\"{x}\"><p:sp><p:txBody><a:p><a:r><a:t>HIDDEN</a:t></a:r></a:p></p:txBody></p:sp></p:ext></p:extLst>";
        string shapeWithExt = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"s\"><a:extLst><a:ext uri=\"{y}\"><a:t>NO</a:t></a:ext></a:extLst></p:cNvPr><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/>"
            + Body("<a:p><a:pPr><a:buChar char=\"x\"/></a:pPr><a:r><a:rPr><a:latin typeface=\"t\"/></a:rPr><a:t>shown</a:t></a:r><a:t>stray</a:t></a:p>")
            + "</p:sp>";
        string pic = "<p:pic><p:nvPicPr><p:cNvPr id=\"3\" name=\"p\" descr=\"alt text\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill/><p:spPr/></p:pic>";
        string slide = Slide(shapeWithExt + pic, extra: hidden);
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", slide));

        using Run run = new(builder);

        AssertItems(run.Scan(), "Run|shown|Slide|0|id=2|body=0|para=0|ph=-");
    }

    // ---- alternate content and Strict --------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Scan_AlternateContent_IsReadAsOneBranch()
    {
        string fallbackChosen =
            "<mc:AlternateContent xmlns:mc=\"" + Mc + "\" xmlns:zz=\"urn:x-not-understood\"><mc:Choice Requires=\"zz\">"
            + Text(2, null, "choice")
            + "</mc:Choice><mc:Fallback>" + Text(3, null, "fallback") + "</mc:Fallback></mc:AlternateContent>";
        string choiceChosen =
            "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice Requires=\"p\">"
            + Text(4, null, "choice")
            + "</mc:Choice><mc:Fallback>" + Text(5, null, "fallback") + "</mc:Fallback></mc:AlternateContent>";
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(fallbackChosen + choiceChosen)));

        using Run run = new(builder);

        AssertItems(
            run.Scan(),
            "Run|fallback|Slide|0|id=3|body=0|para=0|ph=-",
            "Run|choice|Slide|0|id=4|body=0|para=0|ph=-");
    }

    [TestMethod]
    public void Scan_AStrictPackage_ReadsLikeATransitionalOne()
    {
        string slide = Slide(Text(2, "<p:ph type=\"title\"/>", "strict text")).Replace(P, PStrict, StringComparison.Ordinal).Replace(A, AStrict, StringComparison.Ordinal).Replace(R, RStrict, StringComparison.Ordinal);
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OdrStrict + "officeDocument", "ppt/presentation.xml");
        string presentation = "<p:presentation xmlns:p=\"" + PStrict + "\" xmlns:r=\"" + RStrict + "\"><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId1\"/></p:sldIdLst></p:presentation>";
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", presentation).AddRelationship(OdrStrict + "slide", "slides/slide1.xml", id: "rId1"));
        builder.AddPart(new BuilderPart("/ppt/slides/slide1.xml", Pml + "slide+xml", slide));

        using Run run = new(builder);

        AssertItems(run.Scan(), "Run|strict text|Slide|0|id=2|body=0|para=0|ph=Title");
        run.Sink.AssertNone();
    }

    // ---- notes ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Scan_NotesFollowTheirSlide_AndOnlyTheirBodyIsText()
    {
        string notes = Notes(
            Shape(2, "<p:ph type=\"sldImg\"/>", string.Empty)
            + Shape(3, "<p:ph type=\"body\" idx=\"1\"/>", Body("<a:p><a:r><a:t>note one</a:t></a:r></a:p><a:p><a:r><a:t>note two</a:t></a:r><a:br/></a:p>"))
            + Shape(4, "<p:ph type=\"sldNum\" sz=\"quarter\" idx=\"5\"/>", Body("<a:p><a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:t>1</a:t></a:fld></a:p>"))
            + Shape(5, "<p:ph type=\"ftr\" idx=\"4\"/>", Body("<a:p><a:r><a:t>footer</a:t></a:r></a:p>"))
            + Shape(6, string.Empty, Body("<a:p><a:r><a:t>loose text box</a:t></a:r></a:p>")));
        OpcBuilder builder = Deck(
            [("rId1", 256), ("rId2", 257), ("rId3", 258)],
            S("rId1", "slides/slide1.xml", Slide(Text(2, null, "slide one")), "../notesSlides/notesSlide1.xml"),
            S("rId2", "slides/slide2.xml", Slide(Text(2, null, "slide two"))),
            S("rId3", "slides/slide3.xml", Slide(Text(2, null, "slide three")), "../notesSlides/notesSlide3.xml"));
        builder.AddPart(new BuilderPart("/ppt/notesSlides/notesSlide1.xml", Pml + "notesSlide+xml", notes));
        builder.AddPart(new BuilderPart("/ppt/notesSlides/notesSlide3.xml", Pml + "notesSlide+xml", Notes(Shape(9, "<p:ph type=\"body\"/>", Body("<a:p><a:r><a:t>note three</a:t></a:r></a:p>")))));

        using Run run = new(builder);

        AssertItems(
            run.Scan(),
            "Run|slide one|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|note one|NotesSlide|0|id=3|body=0|para=0|ph=Body",
            "Run|note two|NotesSlide|0|id=3|body=0|para=1|ph=Body",
            "LineBreak|\\n|NotesSlide|0|id=3|body=0|para=1|ph=Body",
            "Run|slide two|Slide|1|id=2|body=0|para=0|ph=-",
            "Run|slide three|Slide|2|id=2|body=0|para=0|ph=-",
            "Run|note three|NotesSlide|2|id=9|body=0|para=0|ph=Body");
        Assert.AreEqual("/ppt/notesSlides/notesSlide1.xml", run.Scan().First(static i => i.PartKind == PartKind.NotesSlide).PartName);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void Scan_WithoutNotes_SkipsTheNotesSlides()
    {
        OpcBuilder builder = Deck(
            [("rId1", 256)],
            S("rId1", "slides/slide1.xml", Slide(Text(2, null, "slide")), "../notesSlides/notesSlide1.xml"));
        builder.AddPart(new BuilderPart("/ppt/notesSlides/notesSlide1.xml", Pml + "notesSlide+xml", Notes(Shape(3, "<p:ph type=\"body\"/>", Body("<a:p><a:r><a:t>note</a:t></a:r></a:p>")))));

        using Run run = new(builder);

        AssertItems(run.Scan(new PptxTextScanOptions(IncludeNotes: false)), "Run|slide|Slide|0|id=2|body=0|para=0|ph=-");
        Assert.AreEqual(2, run.Scan(PptxTextScanOptions.Default).Length);
    }

    // ---- damaged input -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Scan_AMalformedSlide_IsReportedWithPS2103AndYieldsNothing_TheOthersAreScanned()
    {
        OpcBuilder builder = Deck(
            [("rId1", 256), ("rId2", 257), ("rId3", 258)],
            S("rId1", "slides/slide1.xml", Slide(Text(2, null, "good one"))),
            S("rId2", "slides/slide2.xml", Slide(Text(2, null, "lost")).Replace("</p:sld>", "<p:oops></p:sld>", StringComparison.Ordinal)),
            S("rId3", "slides/slide3.xml", Slide(Text(2, null, "good three"))));

        using Run run = new(builder);

        AssertItems(
            run.Scan(),
            "Run|good one|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|good three|Slide|2|id=2|body=0|para=0|ph=-");
        run.Sink.AssertCount("PS2103", 1);
        run.Sink.AssertPart("PS2103", "/ppt/slides/slide2.xml");
    }

    [TestMethod]
    public void Scan_ASlideWithADocumentTypeDeclaration_IsUnreadable()
    {
        string slide = "<!DOCTYPE p:sld [<!ENTITY x \"boom\">]>" + Slide(Text(2, null, "&x;"));
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", slide));

        using Run run = new(builder);

        Assert.AreEqual(0, run.Scan().Length);
        run.Sink.AssertCount("PS2103", 1);
    }

    [TestMethod]
    public void Scan_AMalformedNotesSlide_IsReportedAndTheSlideTextStays()
    {
        OpcBuilder builder = Deck(
            [("rId1", 256)],
            S("rId1", "slides/slide1.xml", Slide(Text(2, null, "slide")), "../notesSlides/notesSlide1.xml"));
        builder.AddPart(new BuilderPart("/ppt/notesSlides/notesSlide1.xml", Pml + "notesSlide+xml", Notes(Shape(3, "<p:ph type=\"body\"/>", Body("<a:p><a:r><a:t>partial</a:t></a:r></a:p>"))) + "<unclosed>"));

        using Run run = new(builder);

        AssertItems(run.Scan(), "Run|slide|Slide|0|id=2|body=0|para=0|ph=-");
        run.Sink.AssertPart("PS2103", "/ppt/notesSlides/notesSlide1.xml");
    }

    [TestMethod]
    public void Scan_AMalformedPresentation_HasNoSlidesAndIsReported()
    {
        OpcBuilder builder = DeckWith("<p:broken></p:wrong>", null, [("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(Text(2, null, "x"))));

        using Run run = new(builder);

        Assert.AreEqual(0, run.Scan().Length);
        run.Sink.AssertPart("PS2103", "/ppt/presentation.xml");
    }

    [TestMethod]
    public void Scan_AnUnexpectedRoot_IsReportedWithPS2108AndYieldsNothing()
    {
        OpcBuilder builder = Deck(
            [("rId1", 256), ("rId2", 257)],
            S("rId1", "slides/slide1.xml", Slide(Text(2, null, "good"))),
            S("rId2", "slides/slide2.xml", Slide(Text(2, null, "lost")).Replace("p:sld", "p:sldLayout", StringComparison.Ordinal)));

        using Run run = new(builder);

        AssertItems(run.Scan(), "Run|good|Slide|0|id=2|body=0|para=0|ph=-");
        run.Sink.AssertCount("PS2108", 1);
        run.Sink.AssertPart("PS2108", "/ppt/slides/slide2.xml");
    }

    [TestMethod]
    public void Scan_AnUnexpectedPresentationRoot_IsReportedWithPS2108()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:sld xmlns:p=\"" + P + "\"><p:sldIdLst/></p:sld>"));

        using Run run = new(builder);

        Assert.AreEqual(0, run.Scan().Length);
        run.Sink.AssertCount("PS2108", 1);
    }

    [TestMethod]
    public void Scan_ASlideThatTheListNamesTwice_IsScannedOnceWithPS2109()
    {
        OpcBuilder builder = Deck(
            [("rId1", 256), ("rId2", 257), ("rId1", 258)],
            S("rId1", "slides/slide1.xml", Slide(Text(2, null, "once"))),
            S("rId2", "slides/slide2.xml", Slide(Text(2, null, "second"))));

        using Run run = new(builder);

        AssertItems(
            run.Scan(),
            "Run|once|Slide|0|id=2|body=0|para=0|ph=-",
            "Run|second|Slide|1|id=2|body=0|para=0|ph=-");
        run.Sink.AssertCount("PS2109", 1);
    }

    [TestMethod]
    public void Scan_AListEntryWhoseTargetIsMissing_IsReportedWithPS2104AndSkipped()
    {
        OpcBuilder builder = Deck(
            [("rId1", 256), ("rId2", 257)],
            S("rId1", "slides/slide1.xml", Slide(Text(2, null, "kept"))),
            S("rId2", "slides/ghost.xml", null));

        using Run run = new(builder);

        AssertItems(run.Scan(), "Run|kept|Slide|0|id=2|body=0|para=0|ph=-");
        run.Sink.AssertCount("PS2104", 1);
        Assert.AreEqual(1, run.Scan().Select(static i => i.SlideIndex).Distinct().Count());
    }

    [TestMethod]
    public void Scan_AnEntryWithoutAnIdOrWithAnUnknownOrForeignRelationship_IsSkippedSilently()
    {
        string head = "<p:sldIdLst><p:sldId id=\"256\"/><p:sldId id=\"257\" r:id=\"rIdNone\"/><p:sldId id=\"258\" r:id=\"rIdImage\"/><p:sldId id=\"259\" r:id=\"rId1\"/></p:sldIdLst>";
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(
            new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\">" + head + "</p:presentation>")
                .AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1")
                .AddRelationship(Odr + "image", "slides/slide1.xml", id: "rIdImage"));
        builder.AddPart(new BuilderPart("/ppt/slides/slide1.xml", Pml + "slide+xml", Slide(Text(2, null, "only"))));

        using Run run = new(builder);

        AssertItems(run.Scan(), "Run|only|Slide|0|id=2|body=0|para=0|ph=-");
        AssertSequence<uint?>(run.Scan().Select(static i => i.SlideId).Distinct(), 259u);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void Scan_APackageWithoutAPresentation_YieldsNothing()
    {
        var builder = new OpcBuilder { OmitPackageRelationships = true };
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:presentation xmlns:p=\"" + P + "\"/>"));

        using Run run = new(builder);

        Assert.AreEqual(0, run.Scan().Length);
    }

    [TestMethod]
    public void Scan_APresentationWithoutASlideList_YieldsNothing()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:presentation xmlns:p=\"" + P + "\"><p:sldSz cx=\"1\" cy=\"1\"/></p:presentation>"));

        using Run run = new(builder);

        Assert.AreEqual(0, run.Scan().Length);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void Scan_APartOverTheSizeLimit_FailsTheScanWithTheLimit()
    {
        string many = string.Concat(Enumerable.Range(2, 400).Select(static i => Text(i, null, "t")));
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(many)));

        using Run run = new(builder, ResourceLimits.Server with { MaxXmlPartBytes = 4000 });

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Scan());
        Assert.Contains("PS0511", run.Sink.Codes);
    }

    [TestMethod]
    public void Scan_ACancelledOperation_StopsAtTheFirstSlide()
    {
        OpcBuilder builder = Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(Text(2, null, "x"))));
        using var cancellation = new CancellationTokenSource();
        using Run run = new(builder, cancellation: cancellation.Token);

        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => run.Scan());
    }

    [TestMethod]
    public void Scan_NullArguments_Throw()
    {
        using Run run = new(Deck([("rId1", 256)], S("rId1", "slides/slide1.xml", Slide(Text(2, null, "x")))));

        Assert.ThrowsExactly<ArgumentNullException>(() => new PptxTextScanner(null!, run.Context));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PptxTextScanner(run.Package, null!));
    }

    [TestMethod]
    public void Scan_TwiceOverTheSamePackage_GivesTheSameItems()
    {
        OpcBuilder builder = Deck(
            [("rId1", 256), ("rId2", 257)],
            S("rId1", "slides/slide1.xml", Slide(Text(2, "<p:ph type=\"title\"/>", "one") + Text(3, null, "two"))),
            S("rId2", "slides/slide2.xml", Slide(Text(2, null, "three"))));

        using Run run = new(builder);
        var scanner = new PptxTextScanner(run.Package, run.Context);

        ScannedText[] first = [.. scanner.Scan()];
        ScannedText[] second = [.. scanner.Scan()];

        Assert.IsTrue(first.SequenceEqual(second));
        Assert.AreEqual(3, first.Length);
    }

    // ---- generated decks ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    public void Scan_GeneratedDecks_YieldTheTextThatGeneratedThem(int seed)
    {
        // The generator writes the XML from a description of the deck and computes the expected items from the description.
        var random = new Random(seed);
        string[] texts = ["Alpha", " lead", "trail ", "a  b", "Ünï \u00E9\u4E2D", "<&>", "\"q\" 'q'", "x", "12", "  "];
        string[] placeholders = [string.Empty, "<p:ph type=\"title\"/>", "<p:ph type=\"body\" idx=\"1\"/>", "<p:ph type=\"ftr\"/>", "<p:ph idx=\"10\"/>", "<p:ph type=\"dt\" sz=\"half\"/>"];
        string[] placeholderNames = ["-", "Title", "Body", "Footer", "Object", "DateTime"];
        string[] fieldTypes = ["slidenum", "datetime4", "other"];

        int slideCount = 3 + random.Next(4);
        var slides = new List<(string Xml, uint Id)>();
        var expected = new List<string>();
        for (int s = 0; s < slideCount; s++)
        {
            var shapes = new StringBuilder();
            int shapeCount = random.Next(5);
            for (int sh = 0; sh < shapeCount; sh++)
            {
                uint id = (uint)(2 + sh);
                int ph = random.Next(placeholders.Length);
                var paragraphs = new StringBuilder();
                int paragraphCount = 1 + random.Next(3);
                for (int p = 0; p < paragraphCount; p++)
                {
                    paragraphs.Append("<a:p>");
                    int itemCount = random.Next(5);
                    for (int i = 0; i < itemCount; i++)
                    {
                        string context = string.Create(CultureInfo.InvariantCulture, $"|Slide|{s}|id={id}|body=0|para={p}|ph={placeholderNames[ph]}");
                        switch (random.Next(3))
                        {
                            case 0:
                                string text = texts[random.Next(texts.Length)];
                                paragraphs.Append("<a:r><a:rPr lang=\"en-US\"/><a:t>").Append(SecurityElement.Escape(text)).Append("</a:t></a:r>");
                                expected.Add("Run|" + text + context);
                                break;
                            case 1:
                                paragraphs.Append("<a:br><a:rPr/></a:br>");
                                expected.Add("LineBreak|\\n" + context);
                                break;
                            default:
                                string fieldType = fieldTypes[random.Next(fieldTypes.Length)];
                                string fieldText = texts[random.Next(texts.Length)];
                                paragraphs.Append("<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"").Append(fieldType).Append("\"><a:rPr/><a:t>").Append(SecurityElement.Escape(fieldText)).Append("</a:t></a:fld>");
                                expected.Add("Field|" + fieldText + context + "|field=" + fieldType);
                                break;
                        }
                    }

                    paragraphs.Append("</a:p>");
                }

                shapes.Append(Shape(id, placeholders[ph], Body(paragraphs.ToString())));
            }

            slides.Add((Slide(shapes.ToString()), (uint)(256 + s)));
        }

        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var list = new StringBuilder("<p:sldIdLst>");
        var parts = new List<BuilderPart>();
        for (int s = 0; s < slides.Count; s++)
        {
            list.Append(string.Create(CultureInfo.InvariantCulture, $"<p:sldId id=\"{slides[s].Id}\" r:id=\"rId{s + 1}\"/>"));
            parts.Add(new BuilderPart(string.Create(CultureInfo.InvariantCulture, $"/ppt/slides/slide{s + 1}.xml"), Pml + "slide+xml", slides[s].Xml));
        }

        list.Append("</p:sldIdLst>");
        var presentation = new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\">" + list + "</p:presentation>");
        for (int s = 0; s < slides.Count; s++)
        {
            presentation.AddRelationship(Odr + "slide", string.Create(CultureInfo.InvariantCulture, $"slides/slide{s + 1}.xml"), id: string.Create(CultureInfo.InvariantCulture, $"rId{s + 1}"));
        }

        builder.AddPart(presentation);
        foreach (BuilderPart part in parts)
        {
            builder.AddPart(part);
        }

        using Run run = new(builder);
        ScannedText[] items = run.Scan();

        AssertItems(items, [.. expected]);
        run.Sink.AssertNone();
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------------

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        Assert.IsTrue(expected.SequenceEqual(items), "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    private static string Describe(ScannedText item)
    {
        var text = new StringBuilder();
        text.Append(item.Kind).Append('|').Append(item.Text.Replace("\n", "\\n", StringComparison.Ordinal)).Append('|').Append(item.PartKind).Append('|')
            .Append(item.SlideIndex.ToString(CultureInfo.InvariantCulture)).Append("|id=").Append(item.ShapeId?.ToString(CultureInfo.InvariantCulture) ?? "-")
            .Append("|body=").Append(item.TextBodyIndex.ToString(CultureInfo.InvariantCulture))
            .Append("|para=").Append(item.ParagraphIndex.ToString(CultureInfo.InvariantCulture))
            .Append("|ph=").Append(item.Placeholder?.ToString() ?? "-");
        if (item.FieldType is not null)
        {
            text.Append("|field=").Append(item.FieldType);
        }

        return text.ToString();
    }

    private static void AssertItems(IEnumerable<ScannedText> actual, params string[] expected)
    {
        string[] described = [.. actual.Select(Describe)];
        Assert.IsTrue(
            expected.SequenceEqual(described, StringComparer.Ordinal),
            "Expected:" + Environment.NewLine + string.Join(Environment.NewLine, expected) + Environment.NewLine + "Actual:" + Environment.NewLine + string.Join(Environment.NewLine, described));
    }

    private static string Slide(string shapes, string? extra = null)
    {
        return "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"><p:cSld><p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + shapes
            + "</p:spTree></p:cSld>" + extra + "</p:sld>";
    }

    private static string Notes(string shapes)
    {
        return Slide(shapes).Replace("p:sld", "p:notes", StringComparison.Ordinal);
    }

    private static string Body(string paragraphs)
    {
        return paragraphs.Length == 0 ? string.Empty : "<p:txBody><a:bodyPr/><a:lstStyle/>" + paragraphs + "</p:txBody>";
    }

    // A shape with an id, the markup of its non-visual properties (a p:ph or nothing) and its text body.
    private static string Shape(long id, string? placeholder, string body)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"s\"/><p:cNvSpPr/><p:nvPr>" + placeholder + "</p:nvPr></p:nvSpPr><p:spPr/>" + body + "</p:sp>";
    }

    // A shape with one paragraph of one run.
    private static string Text(long id, string? placeholder, string text)
    {
        return Shape(id, placeholder, Body("<a:p><a:r><a:t>" + text + "</a:t></a:r></a:p>"));
    }

    private static SlideSpec S(string relationshipId, string target, string? xml, string? notesTarget = null)
    {
        return new SlideSpec(relationshipId, target, xml, notesTarget);
    }

    // A deck: the slide list entries (relationship id and slide id) in list order, and the slides that the presentation relates to.
    private static OpcBuilder Deck((string RelationshipId, long SlideId)[] list, params SlideSpec[] slides)
    {
        return DeckWith(null, null, list, slides);
    }

    // The same with markup before the slide list and after it in the presentation part.
    private static OpcBuilder DeckWith(string? presentationHead, string? presentationTail, (string RelationshipId, long SlideId)[] list, params SlideSpec[] slides)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var ids = new StringBuilder();
        foreach ((string relationshipId, long slideId) in list)
        {
            ids.Append("<p:sldId id=\"").Append(slideId.ToString(CultureInfo.InvariantCulture)).Append("\" r:id=\"").Append(relationshipId).Append("\"/>");
        }

        string xml = "<p:presentation xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\">" + presentationHead
            + "<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId100\"/></p:sldMasterIdLst><p:sldIdLst>" + ids + "</p:sldIdLst>" + presentationTail + "</p:presentation>";
        var presentation = new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", xml);
        foreach (SlideSpec spec in slides)
        {
            presentation.AddRelationship(Odr + "slide", spec.Target, id: spec.RelationshipId);
            if (spec.Xml is null)
            {
                continue;
            }

            var slide = new BuilderPart("/ppt/" + spec.Target, Pml + "slide+xml", spec.Xml);
            if (spec.NotesTarget is not null)
            {
                slide.AddRelationship(Odr + "notesSlide", spec.NotesTarget, id: "rIdNotes");
            }

            builder.AddPart(slide);
        }

        builder.AddPart(presentation);
        return builder;
    }

    private sealed record SlideSpec(string RelationshipId, string Target, string? Xml, string? NotesTarget);
    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;
        private readonly PptxTextScanner _scanner;

        public Run(OpcBuilder builder, ResourceLimits? limits = null, CancellationToken cancellation = default)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Context = new PptxReadContext(Scope);
            _scanner = new PptxTextScanner(Package, Context);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PptxReadContext Context { get; }

        public ScannedText[] Scan(PptxTextScanOptions? options = null)
        {
            return [.. _scanner.Scan(options)];
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
