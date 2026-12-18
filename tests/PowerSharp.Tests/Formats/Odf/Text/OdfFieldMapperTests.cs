// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Text;

/// <summary>
/// Tests of <see cref="OdfFieldMapper"/> (T23.08.05, FR-ODP-194, FR-ODP-200, FR-ODP-201, FR-ODP-202, FR-ODP-206): links (external, slide jumps,
/// tooltips, frames), the slide number, date and time fields with the format that is nearest to their data style, document fields that become text
/// with the field preserved, and the header, footer and date-time declarations of a page. The expected format numbers are worked out by hand from the
/// patterns of datetime1 to datetime13 (spec 07 section 3.4), not from the mapper.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-194")]
[Requirement("FR-ODP-200")]
[Requirement("FR-ODP-201")]
[Requirement("FR-ODP-202")]
[Requirement("FR-ODP-206")]
public sealed class OdfFieldMapperTests
{
    private const string Bold = "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-weight=\"bold\"/></style:style>";

    // Data styles (ODF 1.4 part 3 chapter 16): the number: elements of the date and time styles the tests of FR-ODP-206 pick from.
    private const string DataStyles =
        "<number:date-style style:name=\"D1\"><number:month number:style=\"long\"/><number:text>/</number:text><number:day number:style=\"long\"/><number:text>/</number:text><number:year number:style=\"long\"/></number:date-style>"
        + "<number:date-style style:name=\"D2\"><number:day-of-week number:style=\"long\"/><number:text>, </number:text><number:month number:textual=\"true\" number:style=\"long\"/><number:text> </number:text><number:day/><number:text>, </number:text><number:year number:style=\"long\"/></number:date-style>"
        + "<number:date-style style:name=\"D3\"><number:day/><number:text> </number:text><number:month number:textual=\"true\" number:style=\"long\"/><number:text> </number:text><number:year number:style=\"long\"/></number:date-style>"
        + "<number:date-style style:name=\"D4\"><number:month number:textual=\"true\" number:style=\"long\"/><number:text> </number:text><number:day/><number:text>, </number:text><number:year number:style=\"long\"/></number:date-style>"
        + "<number:date-style style:name=\"D5\"><number:day number:style=\"long\"/><number:text>-</number:text><number:month number:textual=\"true\"/><number:text>-</number:text><number:year/></number:date-style>"
        + "<number:date-style style:name=\"D6\"><number:month number:textual=\"true\" number:style=\"long\"/><number:text> </number:text><number:year/></number:date-style>"
        + "<number:date-style style:name=\"D7\"><number:month number:textual=\"true\"/><number:text>-</number:text><number:year/></number:date-style>"
        + "<number:date-style style:name=\"D8\"><number:month/><number:text>/</number:text><number:day/><number:text>/</number:text><number:year number:style=\"long\"/><number:text> </number:text><number:hours/><number:text>:</number:text><number:minutes number:style=\"long\"/><number:text> </number:text><number:am-pm/></number:date-style>"
        + "<number:date-style style:name=\"D9\"><number:month/><number:text>/</number:text><number:day/><number:text>/</number:text><number:year number:style=\"long\"/><number:text> </number:text><number:hours/><number:text>:</number:text><number:minutes number:style=\"long\"/><number:text>:</number:text><number:seconds number:style=\"long\"/><number:text> </number:text><number:am-pm/></number:date-style>"
        + "<number:time-style style:name=\"N10\"><number:hours number:style=\"long\"/><number:text>:</number:text><number:minutes number:style=\"long\"/></number:time-style>"
        + "<number:time-style style:name=\"N11\"><number:hours number:style=\"long\"/><number:text>:</number:text><number:minutes number:style=\"long\"/><number:text>:</number:text><number:seconds number:style=\"long\"/></number:time-style>"
        + "<number:time-style style:name=\"N12\"><number:hours/><number:text>:</number:text><number:minutes number:style=\"long\"/><number:text> </number:text><number:am-pm/></number:time-style>"
        + "<number:time-style style:name=\"N13\"><number:hours/><number:text>:</number:text><number:minutes number:style=\"long\"/><number:text>:</number:text><number:seconds number:style=\"long\"/><number:text> </number:text><number:am-pm/></number:time-style>"
        + "<style:style style:name=\"dp1\" style:family=\"drawing-page\"><style:drawing-page-properties presentation:display-footer=\"false\" presentation:display-date-time=\"false\"/></style:style>";

    private static OdfTextMapperRun CreateRun(Func<string, Slide?>? slides = null, string automaticStyles = "")
    {
        return new OdfTextMapperRun(
            automaticStyles: Bold + DataStyles + automaticStyles,
            extension: run => new OdfFieldMapper(
                run.Scope,
                run.Capture,
                run.Names,
                run.Index,
                OdfStyleSource.Content,
                OdfTextMapperRun.PartName,
                run.Mapper,
                slides));
    }

    private static OdfFieldMapper MapperOf(OdfTextMapperRun run)
    {
        return (OdfFieldMapper)run.Extension;
    }

    private static Slide NewSlide(Presentation presentation, string? name)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.Name = name;
        return slide;
    }

    private static Slide? Find(IReadOnlyList<Slide> slides, string name)
    {
        return slides.FirstOrDefault(slide => slide.Name == name);
    }

    private static string Describe(Paragraph paragraph)
    {
        return string.Join(
            '|',
            paragraph.Items.Select(static item => item switch
            {
                Run run => "[" + run.Text + "]",
                TextField field => "<" + field.Type.Kind + ":" + field.CachedText + ">",
                _ => "{" + item.GetType().Name + "}",
            }));
    }

    // ---- Links (FR-ODP-194) ----

    [TestMethod]
    public void Link_ToAnExternalAddress_IsALinkOnTheRun()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("see <text:a xlink:type=\"simple\" xlink:href=\"https://example.com/a?b=1\">the site</text:a> now");

        Assert.AreEqual("[see ]|[the site]|[ now]", Describe(paragraph));
        Hyperlink? link = ((Run)paragraph.Items[1]).Properties.ClickHyperlink;
        Assert.AreEqual(HyperlinkActionType.Url, link?.ActionType);
        Assert.AreEqual("https://example.com/a?b=1", link?.Url);
        Assert.IsNull(((Run)paragraph.Items[0]).Properties.ClickHyperlink);
        Assert.IsNull(((Run)paragraph.Items[2]).Properties.ClickHyperlink);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Link_Tooltip_IsTheOfficeTitle()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"https://example.com\" office:title=\"Open the site\">go</text:a>");

        Assert.AreEqual("Open the site", ((Run)paragraph.Items[0]).Properties.ClickHyperlink?.Tooltip);
    }

    [TestMethod]
    public void Link_TargetFrame_IsTheFrameName()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"https://example.com\" office:target-frame-name=\"_top\">go</text:a>");

        Assert.AreEqual("_top", ((Run)paragraph.Items[0]).Properties.ClickHyperlink?.TargetFrame);
    }

    [TestMethod]
    public void Link_ShowNew_IsABlankFrame()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"https://example.com\" xlink:show=\"new\">go</text:a>");

        Assert.AreEqual("_blank", ((Run)paragraph.Items[0]).Properties.ClickHyperlink?.TargetFrame);
    }

    [TestMethod]
    public void Link_ToASlide_IsASlideJump()
    {
        var presentation = Presentation.Create();
        var slides = new List<Slide> { NewSlide(presentation, "Intro"), NewSlide(presentation, "Details") };
        using OdfTextMapperRun run = CreateRun(name => Find(slides, name));

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"#Details\" office:title=\"Next\">more</text:a>");

        Hyperlink? link = ((Run)paragraph.Items[0]).Properties.ClickHyperlink;
        Assert.AreEqual(HyperlinkActionType.Slide, link?.ActionType);
        Assert.AreSame(slides[1], link?.TargetSlide);
        Assert.AreEqual("Next", link?.Tooltip);
        Assert.AreEqual(0, MapperOf(run).PendingLinkCount);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Link_ToASlide_WithAnEscapedName_FindsTheSlide()
    {
        var presentation = Presentation.Create();
        var slides = new List<Slide> { NewSlide(presentation, "Page 2") };
        using OdfTextMapperRun run = CreateRun(name => Find(slides, name));

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"#Page%202\">more</text:a>");

        Assert.AreSame(slides[0], ((Run)paragraph.Items[0]).Properties.ClickHyperlink?.TargetSlide);
    }

    [TestMethod]
    public void Link_ToASlideNotReadYet_IsResolvedLater()
    {
        using OdfTextMapperRun run = CreateRun();
        OdfFieldMapper mapper = MapperOf(run);
        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"#Later\" office:title=\"T\" office:target-frame-name=\"_self\">x</text:a><text:a xlink:href=\"#Nowhere\">y</text:a>");
        Assert.AreEqual(2, mapper.PendingLinkCount);
        Assert.AreEqual("#Later", ((Run)paragraph.Items[0]).Properties.ClickHyperlink?.Url);

        var presentation = Presentation.Create();
        Slide later = NewSlide(presentation, "Later");
        mapper.ResolveSlideLinks(name => name == "Later" ? later : null);

        Hyperlink? resolved = ((Run)paragraph.Items[0]).Properties.ClickHyperlink;
        Assert.AreEqual(HyperlinkActionType.Slide, resolved?.ActionType);
        Assert.AreSame(later, resolved?.TargetSlide);
        Assert.AreEqual("T", resolved?.Tooltip);
        Assert.AreEqual("_self", resolved?.TargetFrame);
        Assert.AreEqual(HyperlinkActionType.Url, ((Run)paragraph.Items[1]).Properties.ClickHyperlink?.ActionType);
        CollectionAssert.Contains(run.Codes, "PS2306");
        Assert.AreEqual(0, mapper.PendingLinkCount);
    }

    [TestMethod]
    public void Link_ToASlideThatDoesNotExist_StaysAnAddressAndIsReported()
    {
        var slides = new List<Slide>();
        using OdfTextMapperRun run = CreateRun(name => Find(slides, name));

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"#Gone\">x</text:a>");

        Assert.AreEqual("#Gone", ((Run)paragraph.Items[0]).Properties.ClickHyperlink?.Url);
        CollectionAssert.Contains(run.Codes, "PS2306");
    }

    [TestMethod]
    public void Link_WithoutAnAddress_IsPlainText()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:a>no target</text:a>");

        Assert.AreEqual("[no target]", Describe(paragraph));
        Assert.IsNull(((Run)paragraph.Items[0]).Properties.ClickHyperlink);
        CollectionAssert.Contains(run.Codes, "PS2308");
    }

    [TestMethod]
    public void Link_WithAnUnsafeScheme_IsKeptAsWritten()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"javascript:alert(1)\">x</text:a>");

        Assert.AreEqual("javascript:alert(1)", ((Run)paragraph.Items[0]).Properties.ClickHyperlink?.Url);
    }

    [TestMethod]
    public void Link_Style_FormatsTheLinkText()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"https://example.com\" text:style-name=\"T1\">bold</text:a>plain");

        RunProperties linked = ((Run)paragraph.Items[0]).Properties;
        Assert.IsTrue(linked.Bold);
        Assert.IsNotNull(linked.ClickHyperlink);
        Assert.IsNull(((Run)paragraph.Items[1]).Properties.Bold);
    }

    [TestMethod]
    public void Link_VisitedStyle_IsReported()
    {
        using OdfTextMapperRun run = CreateRun();

        _ = run.ReadParagraph("<text:a xlink:href=\"https://example.com\" text:visited-style-name=\"T1\">x</text:a>");

        CollectionAssert.Contains(run.Codes, "PS2325");
    }

    [TestMethod]
    public void Link_AroundSpans_LinksEveryRun()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"https://example.com\">a<text:span text:style-name=\"T1\">b</text:span>c</text:a>");

        Assert.HasCount(3, paragraph.Items);
        foreach (InlineItem item in paragraph.Items)
        {
            Assert.AreEqual("https://example.com", ((Run)item).Properties.ClickHyperlink?.Url);
        }

        Assert.IsTrue(((Run)paragraph.Items[1]).Properties.Bold);
    }

    [TestMethod]
    public void Link_Attributes_ThatAreNotMapped_ArePreserved()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"https://example.com\" office:name=\"anchor\">x</text:a>");

        Assert.IsTrue(paragraph.HasPreserved);
        Assert.IsTrue(paragraph.Preserved.Any(static p => p.LocalName == "name"));
        Assert.IsFalse(paragraph.Preserved.Any(static p => p.LocalName == "href"));
    }

    [TestMethod]
    public void Link_AroundAField_LinksTheField()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:a xlink:href=\"https://example.com\"><text:page-number>4</text:page-number></text:a>");

        var field = (TextField)paragraph.Items[0];
        Assert.AreEqual("https://example.com", field.Properties.ClickHyperlink?.Url);
    }

    // ---- Page number (FR-ODP-200) ----

    [TestMethod]
    public void PageNumber_IsTheSlideNumberField()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("Slide <text:page-number text:select-page=\"current\">3</text:page-number>");

        Assert.AreEqual("[Slide ]|<SlideNumber:3>", Describe(paragraph));
        Assert.AreEqual(FieldKind.SlideNumber, ((TextField)paragraph.Items[1]).Type.Kind);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void PageNumber_WithoutText_HasNoCachedText()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:page-number/>");

        Assert.AreEqual("<SlideNumber:>", Describe(paragraph));
    }

    [TestMethod]
    public void PageNumber_OfAnotherPage_IsApproximated()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:page-number text:select-page=\"next\">4</text:page-number><text:page-number text:page-adjust=\"2\">5</text:page-number>");

        Assert.AreEqual("<SlideNumber:4>|<SlideNumber:5>", Describe(paragraph));
        Assert.AreEqual(1, run.Codes.Count(static c => c == "PS2325"));
    }

    [TestMethod]
    public void PageNumber_InAStyledSpan_TakesTheFormatting()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:span text:style-name=\"T1\"><text:page-number>1</text:page-number></text:span>");

        Assert.IsTrue(((TextField)paragraph.Items[0]).Properties.Bold);
    }

    [TestMethod]
    public void PageNumber_Text_CountsAgainstTheTextLimit()
    {
        using var run = new OdfTextMapperRun(
            extension: r => new OdfFieldMapper(r.Scope, r.Capture, r.Names, r.Index, OdfStyleSource.Content, OdfTextMapperRun.PartName, r.Mapper),
            limits: ResourceLimits.Server with { MaxTextLength = 3 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => run.ReadParagraph("<text:page-number>12345</text:page-number>"));

        Assert.AreEqual("MaxTextLength", exception.LimitId.Name);
    }

    // ---- Date and time (FR-ODP-202, FR-ODP-206) ----

    [TestMethod]
    [DataRow("D1", 1)]
    [DataRow("D2", 2)]
    [DataRow("D3", 3)]
    [DataRow("D4", 4)]
    [DataRow("D5", 5)]
    [DataRow("D6", 6)]
    [DataRow("D7", 7)]
    [DataRow("D8", 8)]
    [DataRow("D9", 9)]
    public void Date_PicksTheModelFormatNearestToItsDataStyle(string style, int expected)
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:date style:data-style-name=\"" + style + "\" text:date-value=\"2025-03-04\">shown</text:date>");

        var field = (TextField)paragraph.Items[0];
        Assert.AreEqual(expected, field.Type.DateTimeFormatNumber);
        Assert.AreEqual("shown", field.CachedText);
        Assert.IsTrue(StyleNameMemory.TryGet(field, OdfNamespace.Style, "data-style-name", out string name));
        Assert.AreEqual(style, name);
        CollectionAssert.DoesNotContain(run.Codes, "PS2306");
        CollectionAssert.DoesNotContain(run.Codes, "PS2308");
    }

    [TestMethod]
    [DataRow("N10", 10)]
    [DataRow("N11", 11)]
    [DataRow("N12", 12)]
    [DataRow("N13", 13)]
    public void Time_PicksTheModelFormatNearestToItsDataStyle(string style, int expected)
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:time style:data-style-name=\"" + style + "\">1:02</text:time>");

        Assert.AreEqual(expected, ((TextField)paragraph.Items[0]).Type.DateTimeFormatNumber);
        CollectionAssert.DoesNotContain(run.Codes, "PS2325");
    }

    [TestMethod]
    public void Date_NotMatchingAnyFormatExactly_IsApproximated()
    {
        using OdfTextMapperRun run = CreateRun(automaticStyles: "<number:date-style style:name=\"Iso\"><number:year number:style=\"long\"/><number:text>-</number:text><number:month number:style=\"long\"/><number:text>-</number:text><number:day number:style=\"long\"/></number:date-style>");

        Paragraph paragraph = run.ReadParagraph("<text:date style:data-style-name=\"Iso\">2025-03-04</text:date>");

        // Year first has no counterpart; the numeric day and month format 1 is the nearest (the order differs only).
        Assert.AreEqual(1, ((TextField)paragraph.Items[0]).Type.DateTimeFormatNumber);
        CollectionAssert.Contains(run.Codes, "PS2325");
    }

    [TestMethod]
    public void SelectDateTimeFormat_PrefersADateFormatForADateStyleAndATimeFormatForATimeStyle()
    {
        using OdfTextMapperRun run = CreateRun();
        _ = run.ReadParagraph("<text:date style:data-style-name=\"D1\">x</text:date><text:time style:data-style-name=\"N10\">y</text:time>");

        Assert.IsTrue(DataStyleReader.TryReadReferenced(run.Index, "D1", OdfStyleSource.Content, run.Scope, null, out OdfDataStyleDescription date));
        Assert.IsTrue(DataStyleReader.TryReadReferenced(run.Index, "N10", OdfStyleSource.Content, run.Scope, null, out OdfDataStyleDescription time));

        Assert.IsLessThan(10, OdfFieldMapper.SelectDateTimeFormat(date, out _));
        Assert.IsGreaterThanOrEqualTo(10, OdfFieldMapper.SelectDateTimeFormat(time, out _));
    }

    [TestMethod]
    public void Date_WithoutADataStyle_IsTheDefaultDateTimeField()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:date>today</text:date>");

        var field = (TextField)paragraph.Items[0];
        Assert.AreEqual(FieldKind.DateTime, field.Type.Kind);
        Assert.AreEqual(0, field.Type.DateTimeFormatNumber);
        Assert.AreEqual("today", field.CachedText);
    }

    [TestMethod]
    public void Time_WithoutADataStyle_IsATimeFormat()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:time>12:00:00</text:time>");

        Assert.AreEqual(11, ((TextField)paragraph.Items[0]).Type.DateTimeFormatNumber);
    }

    [TestMethod]
    public void Date_WithAMissingDataStyle_IsReportedAndUsesTheDefault()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:date style:data-style-name=\"Nope\">x</text:date>");

        Assert.AreEqual(FieldKind.DateTime, ((TextField)paragraph.Items[0]).Type.Kind);
        CollectionAssert.Contains(run.Codes, "PS2306");
    }

    [TestMethod]
    [DataRow("date")]
    [DataRow("time")]
    public void FixedDateOrTime_IsPlainText(string element)
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("on <text:" + element + " text:fixed=\"true\" style:data-style-name=\"D1\">4 March</text:" + element + ">.");

        Assert.AreEqual("[on 4 March.]", Describe(paragraph));
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void NotFixedDate_IsAField()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:date text:fixed=\"false\" style:data-style-name=\"D1\">x</text:date>");

        Assert.IsInstanceOfType<TextField>(paragraph.Items[0]);
    }

    [TestMethod]
    public void Date_WithAnInvalidFixedFlag_IsReportedAndTreatedAsNotFixed()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:date text:fixed=\"maybe\">x</text:date>");

        Assert.IsInstanceOfType<TextField>(paragraph.Items[0]);
        CollectionAssert.Contains(run.Codes, "PS2308");
    }

    // ---- Document fields (FR-ODP-200) ----

    [TestMethod]
    [DataRow("page-count", "12", "12")]
    [DataRow("title", "My Deck", "My Deck")]
    [DataRow("subject", "Q3", "Q3")]
    [DataRow("description", "A long\n   description", "A long description")]
    [DataRow("keywords", "a, b", "a, b")]
    [DataRow("author-name", "Ann Lee", "Ann Lee")]
    [DataRow("author-initials", "AL", "AL")]
    [DataRow("initial-creator", "Bo", "Bo")]
    [DataRow("creator", "Cy", "Cy")]
    [DataRow("file-name", "deck.odp", "deck.odp")]
    [DataRow("template-name", "Corporate", "Corporate")]
    [DataRow("creation-date", "2025-03-04", "2025-03-04")]
    [DataRow("modification-time", "10:11:12", "10:11:12")]
    [DataRow("word-count", "42", "42")]
    [DataRow("user-defined", "Custom value", "Custom value")]
    public void DocumentField_BecomesItsCurrentText_WithTheFieldPreserved(string element, string content, string expected)
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:" + element + ">" + content + "</text:" + element + ">");

        var text = (Run)paragraph.Items[0];
        Assert.AreEqual(expected, text.Text);
        Assert.HasCount(1, text.Preserved);
        Assert.AreEqual(element, text.Preserved[0].LocalName);
        Assert.IsTrue(run.Codes.Contains("PS2325"), element);
    }

    [TestMethod]
    public void DocumentField_Text_ExpandsSpacesAndTabs()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:author-name>Ann<text:s text:c=\"2\"/>Lee<text:tab/>Jr</text:author-name>");

        Assert.AreEqual("Ann  Lee\tJr", ((Run)paragraph.Items[0]).Text);
    }

    [TestMethod]
    public void DocumentField_WithoutText_IsAnEmptyRunThatKeepsTheField()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:title/>");

        var text = (Run)paragraph.Items[0];
        Assert.AreEqual(string.Empty, text.Text);
        Assert.HasCount(1, text.Preserved);
    }

    [TestMethod]
    public void DocumentField_InsideAStyledSpan_TakesTheFormatting()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:span text:style-name=\"T1\"><text:title>Deck</text:title></text:span>");

        Assert.IsTrue(((Run)paragraph.Items[0]).Properties.Bold);
    }

    [TestMethod]
    public void DocumentField_ReportsOncePerKind()
    {
        using OdfTextMapperRun run = CreateRun();

        _ = run.ReadParagraph("<text:title>a</text:title> <text:title>b</text:title> <text:subject>c</text:subject>");

        Assert.AreEqual(2, run.Sink.Diagnostics.Count(static d => d.Code.Value == "PS2325"));
    }

    [TestMethod]
    public void DocumentField_Text_AboveTheTextLimit_Fails()
    {
        using var run = new OdfTextMapperRun(
            extension: r => new OdfFieldMapper(r.Scope, r.Capture, r.Names, r.Index, OdfStyleSource.Content, OdfTextMapperRun.PartName, r.Mapper),
            limits: ResourceLimits.Server with { MaxTextLength = 5 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => run.ReadParagraph("<text:title>0123456789</text:title>"));

        Assert.AreEqual("MaxTextLength", exception.LimitId.Name);
    }

    [TestMethod]
    public void UnknownField_IsLeftToTheReader()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:script script:language=\"x\" xmlns:script=\"urn:oasis:names:tc:opendocument:xmlns:script:1.0\">s</text:script>");

        Assert.IsInstanceOfType<PreservedInline>(paragraph.Items[0]);
    }

    // ---- Presentation fields (FR-ODP-201) ----

    [TestMethod]
    public void PresentationFields_AreTheDateTimeHeaderAndFooterFields()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<presentation:date-time/><presentation:header/><presentation:footer>f</presentation:footer>");

        Assert.AreEqual("<DateTime:>|<Header:>|<Footer:f>", Describe(paragraph));
        Assert.AreEqual(FieldKind.DateTime, ((TextField)paragraph.Items[0]).Type.Kind);
        Assert.AreEqual(FieldKind.Header, ((TextField)paragraph.Items[1]).Type.Kind);
        Assert.AreEqual(FieldKind.Footer, ((TextField)paragraph.Items[2]).Type.Kind);
    }

    // ---- Declarations (FR-ODP-201) ----

    private static void Declare(OdfTextMapperRun run, string xml)
    {
        using XmlReader reader = run.Open(xml);
        _ = reader.Read();
        while (reader.NodeType == XmlNodeType.Element)
        {
            Assert.IsTrue(MapperOf(run).TryReadDeclaration(reader), reader.LocalName);
        }
    }

    [TestMethod]
    public void Declarations_GiveTheTextsOfThePage()
    {
        using OdfTextMapperRun run = CreateRun();
        Declare(
            run,
            "<presentation:header-decl presentation:name=\"hdr1\">Head<text:s/>line</presentation:header-decl>"
            + "<presentation:footer-decl presentation:name=\"ftr1\">Foot</presentation:footer-decl>"
            + "<presentation:date-time-decl presentation:name=\"dtd1\" presentation:source=\"fixed\">4 March 2025</presentation:date-time-decl>");

        OdfPageHeaderFooter page = MapperOf(run).ResolveHeaderFooter("hdr1", "ftr1", "dtd1", null);

        Assert.AreEqual("Head line", page.HeaderText);
        Assert.AreEqual("Foot", page.FooterText);
        Assert.IsNotNull(page.DateTime);
        Assert.IsTrue(page.DateTime.IsFixed);
        Assert.AreEqual("4 March 2025", page.DateTime.Text);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Declarations_OfACurrentDate_GiveTheFormatOfTheirDataStyle()
    {
        using OdfTextMapperRun run = CreateRun();
        Declare(run, "<presentation:date-time-decl presentation:name=\"dtd1\" presentation:source=\"current-date\" style:data-style-name=\"D4\"/>");

        OdfPageHeaderFooter page = MapperOf(run).ResolveHeaderFooter(null, null, "dtd1", null);

        Assert.IsNotNull(page.DateTime);
        Assert.IsFalse(page.DateTime.IsFixed);
        Assert.IsNull(page.DateTime.Text);
        Assert.AreEqual(4, page.DateTime.Format.DateTimeFormatNumber);
        Assert.AreEqual("D4", page.DateTime.DataStyleName);
    }

    [TestMethod]
    public void Declarations_WithoutADataStyle_UseTheDefaultDateFormat()
    {
        using OdfTextMapperRun run = CreateRun();
        Declare(run, "<presentation:date-time-decl presentation:name=\"dtd1\" presentation:source=\"current-date\"/>");

        OdfPageHeaderFooter page = MapperOf(run).ResolveHeaderFooter(null, null, "dtd1", null);

        Assert.AreEqual(FieldKind.DateTime, page.DateTime?.Format.Kind);
        Assert.IsNull(page.DateTime?.DataStyleName);
    }

    [TestMethod]
    public void DisplayFlags_DefaultToTrue_AndFollowTheStyleOfThePage()
    {
        using OdfTextMapperRun run = CreateRun();
        Assert.IsTrue(run.Resolver.TryFindReferenced(OdfStyleFamily.DrawingPage, "dp1", OdfStyleSource.Content, null, out OdfStyle style));
        OdfStyleLayers layers = OdfStyleLayers.Create(run.Resolver, run.Index).WithChain(style);

        OdfPageHeaderFooter withoutStyle = MapperOf(run).ResolveHeaderFooter(null, null, null, null);
        OdfPageHeaderFooter withStyle = MapperOf(run).ResolveHeaderFooter(null, null, null, layers);

        Assert.IsTrue(withoutStyle.SlideNumberVisible && withoutStyle.FooterVisible && withoutStyle.DateTimeVisible && withoutStyle.HeaderVisible);
        Assert.IsTrue(withStyle.SlideNumberVisible);
        Assert.IsTrue(withStyle.HeaderVisible);
        Assert.IsFalse(withStyle.FooterVisible);
        Assert.IsFalse(withStyle.DateTimeVisible);
    }

    [TestMethod]
    public void Declaration_ThatThePageNamesButDoesNotExist_IsReported()
    {
        using OdfTextMapperRun run = CreateRun();

        OdfPageHeaderFooter page = MapperOf(run).ResolveHeaderFooter("h", "f", "d", null);

        Assert.IsNull(page.HeaderText);
        Assert.IsNull(page.FooterText);
        Assert.IsNull(page.DateTime);
        Assert.AreEqual(3, run.Codes.Count(static c => c == "PS2306"));
    }

    [TestMethod]
    public void Declaration_WithADuplicateName_KeepsTheFirstAndIsReported()
    {
        using OdfTextMapperRun run = CreateRun();
        Declare(run, "<presentation:footer-decl presentation:name=\"f\">one</presentation:footer-decl><presentation:footer-decl presentation:name=\"f\">two</presentation:footer-decl>");

        Assert.AreEqual("one", MapperOf(run).ResolveHeaderFooter(null, "f", null, null).FooterText);
        CollectionAssert.Contains(run.Codes, "PS2306");
    }

    [TestMethod]
    public void Declaration_WithoutAName_IsReported()
    {
        using OdfTextMapperRun run = CreateRun();
        Declare(run, "<presentation:footer-decl>one</presentation:footer-decl>");

        CollectionAssert.Contains(run.Codes, "PS2308");
    }

    [TestMethod]
    public void TryReadDeclaration_OfAnotherElement_ReturnsFalse()
    {
        using OdfTextMapperRun run = CreateRun();
        using XmlReader reader = run.Open("<text:p>x</text:p>");
        _ = reader.Read();

        Assert.IsFalse(MapperOf(run).TryReadDeclaration(reader));
        Assert.AreEqual("p", reader.LocalName);
    }

    [TestMethod]
    public void Declarations_AboveTheTextLimit_Fail()
    {
        using var run = new OdfTextMapperRun(
            extension: r => new OdfFieldMapper(r.Scope, r.Capture, r.Names, r.Index, OdfStyleSource.Content, OdfTextMapperRun.PartName, r.Mapper),
            limits: ResourceLimits.Server with { MaxTextLength = 40 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Declare(run, "<presentation:footer-decl presentation:name=\"f\">0123456789012345678901234567890123456789</presentation:footer-decl>"));

        Assert.AreEqual("MaxTextLength", exception.LimitId.Name);
    }

    // ---- Composition ----

    [TestMethod]
    public void Mapper_ForwardsFormattingToItsFormattingExtension()
    {
        using OdfTextMapperRun run = CreateRun();

        Paragraph paragraph = run.ReadParagraph("<text:span text:style-name=\"T1\">bold</text:span>");

        Assert.IsTrue(((Run)paragraph.Items[0]).Properties.Bold);
    }

    [TestMethod]
    public void Mapper_WithoutAFormattingExtension_StillReadsFields()
    {
        using var run = new OdfTextMapperRun(
            extension: r => new OdfFieldMapper(r.Scope, r.Capture, r.Names, r.Index, OdfStyleSource.Content, OdfTextMapperRun.PartName));

        Paragraph paragraph = run.ReadParagraph("<text:page-number>2</text:page-number><text:a xlink:href=\"https://example.com\">x</text:a>");

        Assert.AreEqual("<SlideNumber:2>|[x]", Describe(paragraph));
    }

    [TestMethod]
    public void Constructor_WithoutArguments_Throws()
    {
        using OdfTextMapperRun run = CreateRun();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfFieldMapper(null!, run.Capture, run.Names));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfFieldMapper(run.Scope, null!, run.Names));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfFieldMapper(run.Scope, run.Capture, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MapperOf(run).ResolveSlideLinks(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MapperOf(run).TryReadDeclaration(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => OdfFieldMapper.SelectDateTimeFormat(null!, out _));
    }
}
