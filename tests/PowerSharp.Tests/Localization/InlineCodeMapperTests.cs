// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Enhancements;
using PowerSharp.Equations;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization;

/// <summary>
/// Inline codes of XLIFF units (T40.19.02, FR-ENH-140): formatting spans, hyperlinks, fields, line breaks, paragraph breaks,
/// equations and preserved content as <c>pc</c> and <c>ph</c> codes with the original data they point at.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-140")]
public sealed class InlineCodeMapperTests
{
    private static readonly Guid s_seed = new("5b1d7e20-93c4-4f58-8a16-0c2e4d9b7a31");

    // A deck with one text shape whose body has one empty paragraph.
    private static (Presentation Deck, Paragraph Paragraph) NewDeck()
    {
        var deck = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var slide = new Slide(deck) { PageId = 256 };
        Assert.IsTrue(deck.PageIds.TryReserve(PageKind.Slide, 256), "The test gives the slide its own ID.");
        deck.Slides.AttachLast(slide);
        var shape = new TextShape();
        slide.Shapes.Shapes.Add(shape);
        return (deck, shape.EnsureTextBody().Paragraphs[0]);
    }

    private static XliffUnit[] Units(Presentation deck, XliffOptions? options = null)
    {
        return [.. XliffSegmenter.Segment(deck, options ?? XliffOptions.Default).EnumerateUnits()];
    }

    private static InlineCodedText MapOnly(Presentation deck, XliffOptions? options = null)
    {
        return InlineCodeMapper.Map(Units(deck, options).Single(), options ?? XliffOptions.Default);
    }

    private static RunProperties Props(bool? bold = null, bool? italic = null, string? language = null)
    {
        return new RunProperties { Bold = bold, Italic = italic, Language = language };
    }

    // The nodes as a compact string, written independently of the model: <pc ID DATA TYPE [SUBTYPE] [nodelete] [nocopy] [noreorder]>..</pc>
    // and <ph .../> with =EQUIV when the code has one.
    private static string Render(IReadOnlyList<InlineNode> nodes)
    {
        return string.Concat(nodes.Select(Render));
    }

    private static string Render(InlineNode node)
    {
        if (node is InlineText text)
        {
            return text.Text;
        }

        var code = (InlineCode)node;
        string head = (code.IsPlaceholder ? "<ph " : "<pc ")
            + code.Id
            + (code.DataRef is null ? string.Empty : " " + code.DataRef)
            + " " + code.Type
            + (code.SubType is null ? string.Empty : " " + code.SubType)
            + (code.CanDelete ? string.Empty : " nodelete")
            + (code.CanCopy ? string.Empty : " nocopy")
            + (code.CanReorder ? string.Empty : " noreorder")
            + (code.EquivalentText is null ? string.Empty : " =" + code.EquivalentText);
        return code.IsPlaceholder ? head + "/>" : head + ">" + Render(code.Children) + "</pc>";
    }

    private static string[] DataValues(InlineCodedText text)
    {
        return [.. text.Data.Select(static d => d.Id + "=" + d.Value)];
    }

    private static void AssertData(InlineCodedText text, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, DataValues(text));
    }
    // ------------------------------------------------------------------ formatting spans

    [TestMethod]
    public void Plain_RunsOfTheSameFormattingAreOneTextWithoutCodes()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("Hello ", Props(bold: true));
        _ = paragraph.AppendRun("world", Props(bold: true));

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("Hello world", Render(result.Nodes));
        Assert.AreEqual(1, result.Nodes.Count);
        Assert.AreEqual(0, result.CodeCount);
        Assert.AreEqual(0, result.MaxDepth);
        Assert.AreEqual(0, result.Data.Count);
    }

    [TestMethod]
    public void BoldSpan_RunThatDiffersFromTheFirstRunBecomesAPairedCode()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("Hello ");
        _ = paragraph.AppendRun("bold", Props(bold: true));
        _ = paragraph.AppendRun(" world");

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("Hello <pc 1 d1 fmt xlf:b>bold</pc> world", Render(result.Nodes));
        AssertData(result, "d1=rPr;b=1");
        Assert.AreEqual(1, result.CodeCount);
        Assert.AreEqual(1, result.MaxDepth);
        Assert.AreEqual("Hello bold world", result.ToPlainText());
        var span = (InlineCode)result.Nodes[1];
        Assert.AreEqual(InlineCodeKind.Format, span.Kind);
        Assert.IsFalse(span.IsPlaceholder);
    }

    [TestMethod]
    public void Baseline_IsTheFirstRunNotThePlainFormatting()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("Title ", Props(bold: true));
        _ = paragraph.AppendRun("plain");
        _ = paragraph.AppendRun(" again", Props(bold: true));

        InlineCodedText result = MapOnly(deck);

        // The first run is bold, so the bold text is plain and the run that declares nothing is the span.
        Assert.AreEqual("Title <pc 1 d1 fmt>plain</pc> again", Render(result.Nodes));
        AssertData(result, "d1=rPr");
    }

    [TestMethod]
    public void Spans_AdjacentRunsOfOneFormattingMergeAndEqualDataIsShared()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("a ");
        _ = paragraph.AppendRun("x", Props(italic: true));
        _ = paragraph.AppendRun("y", Props(italic: true));
        _ = paragraph.AppendRun(" b ");
        _ = paragraph.AppendRun("z", Props(italic: true));

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("a <pc 1 d1 fmt xlf:i>xy</pc> b <pc 2 d1 fmt xlf:i>z</pc>", Render(result.Nodes));
        AssertData(result, "d1=rPr;i=1");
        Assert.AreEqual(2, result.CodeCount);
    }

    [TestMethod]
    public void Spans_DifferentFormattingsAreSeparateSpansWithOwnData()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("a ");
        _ = paragraph.AppendRun("b", Props(bold: true));
        _ = paragraph.AppendRun("c", Props(bold: true, italic: true));

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("a <pc 1 d1 fmt xlf:b>b</pc><pc 2 d2 fmt>c</pc>", Render(result.Nodes));
        AssertData(result, "d1=rPr;b=1", "d2=rPr;b=1;i=1");
    }

    [TestMethod]
    public void Data_ListsEveryDeclaredValueInAFixedOrderAndEscapesSeparators()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("a ");
        var properties = new RunProperties
        {
            Size = Length.FromCentipoints(1800),
            Bold = false,
            Underline = TextUnderline.Single,
            Strike = TextStrike.Double,
            Caps = TextCaps.Small,
            Spacing = Length.FromCentipoints(-50),
            Language = "de-DE",
            Bookmark = " x;y=100% ",
            Latin = new TextFont("Segoe UI") { PitchFamily = 34, Charset = 0 },
            RightToLeft = false,
            Dirty = false,
            SpellingError = true,
        };
        _ = paragraph.AppendRun("b", properties);

        InlineCodedText result = MapOnly(deck);

        // sz in 1/100 pt, flags as 1 and 0, enumeration names, edge spaces and % ; = as %XXXX; no proofing state.
        AssertData(result, "d1=rPr;sz=1800;b=0;u=Single;strike=Double;cap=Small;spc=-50;lang=de-DE;bmk=%0020x%003By%003D100%0025%0020;latin=Segoe UI;latin.pitch=34;latin.charset=0;rtl=0");
        Assert.AreEqual("a <pc 1 d1 fmt>b</pc>", Render(result.Nodes));
    }

    [TestMethod]
    public void Spans_UnderlineOnlyGivesTheUnderlineSubType()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("a ");
        _ = paragraph.AppendRun("b", new RunProperties { Underline = TextUnderline.Single });

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("a <pc 1 d1 fmt xlf:u>b</pc>", Render(result.Nodes));
    }

    [TestMethod]
    public void Spans_ProofingStateIsNotFormattingAndLanguageIs()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("a ", new RunProperties { Dirty = false });
        _ = paragraph.AppendRun("b ", new RunProperties { SpellingError = true, SmartTagClean = false, SmartTagId = 3 });
        _ = paragraph.AppendRun("c", Props(language: "fr-FR"));

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("a b <pc 1 d1 fmt>c</pc>", Render(result.Nodes));
        AssertData(result, "d1=rPr;lang=fr-FR");
    }

    [TestMethod]
    public void Runs_WithoutTextGiveNothingAndDoNotDecideTheBaseline()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun(string.Empty, Props(bold: true));
        _ = paragraph.AppendRun("a ");
        _ = paragraph.AppendRun(string.Empty, Props(italic: true));
        _ = paragraph.AppendRun("b", Props(bold: true));
        _ = paragraph.AppendRun(string.Empty, Props(italic: true));
        _ = paragraph.AppendRun("c", Props(bold: true));

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("a <pc 1 d1 fmt xlf:b>bc</pc>", Render(result.Nodes));
        Assert.AreEqual(1, result.CodeCount);
    }

    [TestMethod]
    public void Spans_FormattingThatOnlyDiffersInPreservedXmlIsDifferent()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("a ");
        Run second = paragraph.AppendRun("b");
        second.Properties.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.AfterChild(0),
            "http://schemas.openxmlformats.org/drawingml/2006/main",
            "solidFill",
            "<a:solidFill xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:srgbClr val=\"FF0000\"/></a:solidFill>",
            prefix: "a"));

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("a <pc 1 d1 fmt>b</pc>", Render(result.Nodes));
        Assert.Contains("x=<a:solidFill", result.Data[0].Value);
    }

    // ------------------------------------------------------------------ hyperlinks and nesting

    [TestMethod]
    public void Hyperlink_BecomesAPairedCodeWithTheTargetInTheData()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        RunProperties linked = new() { ClickHyperlink = Hyperlink.ToUrl("https://example.com/a;b") with { Tooltip = "Docs" } };
        _ = paragraph.AppendRun("See ");
        _ = paragraph.AppendRun("the ", linked);
        _ = paragraph.AppendRun("docs", linked);
        _ = paragraph.AppendRun(" now");

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("See <pc 1 d1 link>the docs</pc> now", Render(result.Nodes));
        AssertData(result, "d1=hlink;action=Url;url=https://example.com/a%003Bb;tooltip=Docs");
        Assert.AreEqual(InlineCodeKind.Link, ((InlineCode)result.Nodes[1]).Kind);
    }

    [TestMethod]
    public void Nested_FormattedSpanInsideALinkNestsInIt()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        var link = Hyperlink.ToUrl("https://example.com/a");
        _ = paragraph.AppendRun("See ");
        _ = paragraph.AppendRun("the ", new RunProperties { ClickHyperlink = link });
        _ = paragraph.AppendRun("docs", new RunProperties { ClickHyperlink = link, Bold = true });
        _ = paragraph.AppendRun(" now");

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("See <pc 1 d1 link>the <pc 2 d2 fmt xlf:b>docs</pc></pc> now", Render(result.Nodes));
        AssertData(result, "d1=hlink;action=Url;url=https://example.com/a", "d2=rPr;b=1");
        Assert.AreEqual(2, result.MaxDepth);
        Assert.AreEqual(2, result.CodeCount);
    }

    [TestMethod]
    public void Hyperlink_DifferentTargetsAreSeparateCodesAndASlideTargetKeepsItsID()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        Slide target = deck.Slides[0];
        _ = paragraph.AppendRun("a", new RunProperties { ClickHyperlink = Hyperlink.ToUrl("mailto:a@example.com") });
        _ = paragraph.AppendRun("b", new RunProperties { ClickHyperlink = Hyperlink.ToSlide(target) });

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("<pc 1 d1 link>a</pc><pc 2 d2 link>b</pc>", Render(result.Nodes));
        AssertData(result, "d1=hlink;action=Url;url=mailto:a@example.com", "d2=hlink;action=Slide;slide=256");
    }

    [TestMethod]
    public void Hyperlink_LinkedFieldAndBreakStayInsideTheLinkAndHoverGoesToTheFormatting()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        RunProperties linked = new() { ClickHyperlink = Hyperlink.ToUrl("https://example.com/") };
        _ = paragraph.AppendRun("Go ", linked);
        _ = paragraph.AppendLineBreak(linked);
        _ = paragraph.AppendRun("on", linked);
        _ = paragraph.AppendRun(" ", new RunProperties { HoverHyperlink = Hyperlink.ToUrl("https://example.com/h") });

        InlineCodedText result = MapOnly(deck);

        // The hover link is formatting of the last run; the link span ends where the click link does.
        Assert.AreEqual("<pc 1 d1 link>Go <ph 2 fmt xlf:lb nodelete/>on</pc><pc 3 d2 fmt> </pc>", Render(result.Nodes));
        AssertData(result, "d1=hlink;action=Url;url=https://example.com/", "d2=rPr;hover=action%003DUrl%003Burl%003Dhttps://example.com/h");
    }

    [TestMethod]
    public void Nesting_BeyondTheLimitFailsAndAtTheLimitPasses()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        var link = Hyperlink.ToUrl("https://example.com/a");
        _ = paragraph.AppendRun("the ", new RunProperties { ClickHyperlink = link });
        _ = paragraph.AppendRun("docs", new RunProperties { ClickHyperlink = link, Bold = true });
        var atLimit = new XliffOptions { Limits = new EnhancementLimits { MaxXliffInlineNestingDepth = 2 } };
        var below = new XliffOptions { Limits = new EnhancementLimits { MaxXliffInlineNestingDepth = 1 } };

        Assert.AreEqual(2, MapOnly(deck, atLimit).MaxDepth);
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => MapOnly(deck, below));

        Assert.AreEqual("MaxXliffInlineNestingDepth", exception.LimitId.Name);
        Assert.AreEqual(1, exception.ConfiguredValue);
        Assert.AreEqual(2, exception.ObservedValue);
    }

    // ------------------------------------------------------------------ fields, breaks and the rest

    [TestMethod]
    public void Field_BecomesAPlaceholderThatCannotBeDeletedWithItsCachedTextAsEquivalent()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("Slide ");
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        field.CachedText = "5";
        _ = paragraph.AppendRun(" of ");
        TextField date = paragraph.AppendField(FieldType.DateTimeFormat(2));
        date.CachedText = string.Empty;

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("Slide <ph 1 d1 other ps:slide-number nodelete nocopy =5/> of <ph 2 d2 other ps:date-time nodelete nocopy/>", Render(result.Nodes));
        Assert.AreEqual(2, result.Data.Count);
        string expectedGuid = field.Id.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual("fld;type=slidenum;guid=" + expectedGuid + ";text=5;para=0;item=1", result.Data[0].Value);
        string expectedDateGuid = date.Id.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual("fld;type=datetime2;guid=" + expectedDateGuid + ";text=;para=0;item=3", result.Data[1].Value);
        var code = (InlineCode)result.Nodes[1];
        Assert.AreEqual(InlineCodeKind.Field, code.Kind);
        Assert.IsTrue(code.IsPlaceholder);
        Assert.IsTrue(code.CanReorder);
        Assert.AreEqual("slide number", code.Display);
        Assert.AreEqual("Slide  of ", result.ToPlainText());
    }

    [TestMethod]
    public void Field_UnknownTypeAndFormattingAreKept()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("x");
        TextField field = paragraph.AppendField(new FieldType("custom"), new RunProperties { Bold = true });
        field.CachedText = "v";

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("x<ph 1 d1 other ps:field nodelete nocopy =v/>", Render(result.Nodes));
        string expectedGuid = field.Id.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual("fld;type=custom;guid=" + expectedGuid + ";text=v;para=0;item=1;b=1", result.Data[0].Value);
    }

    [TestMethod]
    public void LineBreak_BecomesAPlaceholderThatCannotBeDeleted()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("Line one");
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun("line two");

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("Line one<ph 1 fmt xlf:lb nodelete/>line two", Render(result.Nodes));
        Assert.AreEqual(0, result.Data.Count, "A break that declares nothing needs no data.");
        var code = (InlineCode)result.Nodes[1];
        Assert.AreEqual(InlineCodeKind.LineBreak, code.Kind);
        Assert.IsNull(code.DataRef);
        Assert.AreEqual("Line oneline two", result.ToPlainText());
    }

    [TestMethod]
    public void LineBreak_DeclaredPropertiesGoToTheData()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("a");
        _ = paragraph.AppendLineBreak(new RunProperties { Size = Length.FromCentipoints(2400) });
        _ = paragraph.AppendRun("b");

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("a<ph 1 d1 fmt xlf:lb nodelete/>b", Render(result.Nodes));
        AssertData(result, "d1=br;sz=2400");
    }

    [TestMethod]
    public void Field_BreakAndSpanKeepDocumentOrderIDsAndSharedData()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("a ");
        _ = paragraph.AppendRun("b", Props(bold: true));
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun("c", Props(bold: true));
        _ = paragraph.AppendLineBreak();

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("a <pc 1 d1 fmt xlf:b>b</pc><ph 2 fmt xlf:lb nodelete/><pc 3 d1 fmt xlf:b>c</pc><ph 4 fmt xlf:lb nodelete/>", Render(result.Nodes));
        Assert.AreEqual(4, result.CodeCount);
        Assert.AreEqual(1, result.Data.Count);
    }

    [TestMethod]
    public void Math_AndPreservedContentBecomePlaceholdersThatPointAtTheirItem()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("E = ");
        paragraph.InsertItem(1, MathItem.FromContent(new MathZone()));
        paragraph.InsertItem(
            2,
            new PreservedInline(PreservedPayload.CreateXml(
                PreservedFormat.Ooxml,
                PreservedKind.Element,
                PreservedAnchor.AfterChild(0),
                "urn:x",
                "foo",
                "<x:foo xmlns:x=\"urn:x\"/>",
                prefix: "x")));

        InlineCodedText result = MapOnly(deck);

        Assert.AreEqual("E = <ph 1 d1 other ps:math nodelete nocopy/><ph 2 d2 other ps:preserved nodelete nocopy/>", Render(result.Nodes));
        AssertData(result, "d1=math;para=0;item=1", "d2=preserved;para=0;item=2");
        Assert.AreEqual(InlineCodeKind.Math, ((InlineCode)result.Nodes[1]).Kind);
        Assert.AreEqual(InlineCodeKind.Preserved, ((InlineCode)result.Nodes[2]).Kind);
    }

    // ------------------------------------------------------------------ units

    [TestMethod]
    public void ShapeGranularity_ParagraphsAreJoinedByABreakCodeAndEachHasItsOwnBaseline()
    {
        (Presentation deck, Paragraph first) = NewDeck();
        TextBody body = first.Body!;
        _ = first.AppendRun("One ");
        _ = first.AppendRun("bold", Props(bold: true));
        _ = body.AddParagraph().AppendRun("Two ", Props(bold: true));
        _ = body.AddParagraph();
        _ = body.AddParagraph().AppendRun("Three");
        var options = new XliffOptions { Granularity = XliffGranularity.Shape };

        InlineCodedText result = MapOnly(deck, options);

        // Paragraph 1 starts bold, so its bold text is plain there; paragraph 3 (index 3) is plain again; the empty one is skipped.
        Assert.AreEqual(
            "One <pc 1 d1 fmt xlf:b>bold</pc><ph 2 other ps:paragraph nodelete nocopy noreorder/>Two <ph 3 other ps:paragraph nodelete nocopy noreorder/>Three",
            Render(result.Nodes));
        AssertData(result, "d1=rPr;b=1");
        var separator = (InlineCode)result.Nodes[2];
        Assert.AreEqual(InlineCodeKind.ParagraphBreak, separator.Kind);
        Assert.IsNull(separator.DataRef);
        Assert.IsFalse(separator.CanReorder);
    }

    [TestMethod]
    public void Paragraph_GranularityUnitHoldsOnlyItsParagraph()
    {
        (Presentation deck, Paragraph first) = NewDeck();
        _ = first.AppendRun("One");
        _ = first.Body!.AddParagraph().AppendRun("Two ");
        _ = first.Body!.Paragraphs[1].AppendRun("b", Props(bold: true));

        XliffUnit[] units = Units(deck);
        InlineCodedText second = InlineCodeMapper.Map(units[1], XliffOptions.Default);

        Assert.AreEqual(2, units.Length);
        Assert.AreEqual("Two <pc 1 d1 fmt xlf:b>b</pc>", Render(second.Nodes));
    }

    [TestMethod]
    public void Unit_WithoutATextBodyIsOneTextNode()
    {
        var deck = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var slide = new Slide(deck) { PageId = 256 };
        Assert.IsTrue(deck.PageIds.TryReserve(PageKind.Slide, 256), "The test gives the slide its own ID.");
        deck.Slides.AttachLast(slide);
        var shape = new TextShape { AltText = "A bar chart; sales rose" };
        slide.Shapes.Shapes.Add(shape);

        XliffUnit unit = Units(deck).Single();
        InlineCodedText result = InlineCodeMapper.Map(unit, XliffOptions.Default);

        Assert.AreEqual(XliffUnitKind.AltText, unit.Kind);
        Assert.AreEqual("A bar chart; sales rose", Render(result.Nodes));
        Assert.AreEqual(0, result.CodeCount);
        Assert.AreEqual(0, result.Data.Count);
    }

    [TestMethod]
    public void Map_IsDeterministicAndRejectsNullArguments()
    {
        (Presentation deck, Paragraph paragraph) = NewDeck();
        _ = paragraph.AppendRun("a ");
        _ = paragraph.AppendRun("b", Props(bold: true));
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendField(FieldType.SlideNumber);
        XliffUnit unit = Units(deck).Single();

        InlineCodedText first = InlineCodeMapper.Map(unit, XliffOptions.Default);
        InlineCodedText second = InlineCodeMapper.Map(unit, XliffOptions.Default);

        Assert.AreEqual(Render(first.Nodes), Render(second.Nodes));
        CollectionAssert.AreEqual(DataValues(first), DataValues(second));
        _ = Assert.Throws<ArgumentNullException>(() => InlineCodeMapper.Map(null!, XliffOptions.Default));
        _ = Assert.Throws<ArgumentNullException>(() => InlineCodeMapper.Map(unit, null!));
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
