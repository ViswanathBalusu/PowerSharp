// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Styles;

namespace PowerSharp.Tests.Formats.Odf.Text;

/// <summary>
/// Tests of <see cref="OdfListMapper"/> and <see cref="NumberFormatMap"/> (T23.08.02, FR-ODP-192, FR-ODP-198, FR-ODP-199, spec 23 sections 5.8 and 6.7):
/// list levels from nesting, headers, the numbers of continued and restarted lists, the three kinds of list level, the two modes of indent, the master's
/// outline lists and every row of table 5.8. The expected numbers and EMU values are worked out by hand: 1 cm is 360000 EMU, and the model continues a
/// numbered sequence while the scheme and the start value stay the same (spec 11 section 6.2).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-192")]
[Requirement("FR-ODP-198")]
[Requirement("FR-ODP-199")]
[Requirement("SR-ODP-030")]
public sealed class OdfListMapperTests
{
    private const string PartName = "content.xml";
    private const string Declarations =
        StyleEmissionRun.Namespaces + " xmlns:xlink=\"http://www.w3.org/1999/xlink\" xmlns:xml=\"http://www.w3.org/XML/1998/namespace\"";

    internal const string BulletStyle =
        "<text:list-style style:name=\"B\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"-\">"
        + "<style:list-level-properties text:space-before=\"0.5cm\" text:min-label-width=\"0.4cm\"/></text:list-level-style-bullet>"
        + "<text:list-level-style-bullet text:level=\"2\" text:bullet-char=\"*\">"
        + "<style:list-level-properties text:space-before=\"1cm\" text:min-label-width=\"0.4cm\"/></text:list-level-style-bullet></text:list-style>";

    private const string NumberedStyle =
        "<text:list-style style:name=\"N\"><text:list-level-style-number text:level=\"1\" style:num-format=\"1\" style:num-suffix=\".\">"
        + "<style:list-level-properties text:space-before=\"0cm\" text:min-label-width=\"1cm\"/></text:list-level-style-number></text:list-style>";

    // One mapper pair behind one reader, as the reader of a part uses them.
    internal sealed class Composite : IOdfTextExtension
    {
        public Composite(OdfParagraphPropertiesMapper? paragraph, OdfListMapper list)
        {
            Paragraph = paragraph;
            List = list;
        }

        public OdfParagraphPropertiesMapper? Paragraph { get; }

        public OdfListMapper List { get; }

        public void FormatParagraph(Paragraph paragraph, in OdfParagraphStyleRefs refs)
        {
            Paragraph?.FormatParagraph(paragraph, in refs);
        }

        public void FormatRun(RunProperties target, in OdfParagraphStyleRefs paragraph, IReadOnlyList<OdfSpanStyleRefs> spans)
        {
        }

        public bool TryReadInline(XmlReader reader, OdfInlineSink sink)
        {
            return false;
        }

        public void BeginTextBody()
        {
            List.BeginTextBody();
        }

        public void FormatParagraphList(Paragraph paragraph, in OdfParagraphStyleRefs refs, OdfListPosition? list)
        {
            List.FormatParagraphList(paragraph, in refs, list);
        }
    }

    internal sealed class Run : IDisposable
    {
        private readonly StyleEmissionRun _styles;

        public Run(string contentStyles, bool paragraphMapper = false, string stylesBody = "")
        {
            _styles = new StyleEmissionRun();
            _styles.ReadStylesPart(stylesBody);
            _styles.ReadContentPart("<office:automatic-styles>" + contentStyles + "</office:automatic-styles>");
            var emitter = new TextStyleEmitter(_styles.Resolver, _styles.Index);
            Mapper = new OdfListMapper(_styles.Resolver, _styles.Index, _styles.Scope);
            ParagraphMapper = paragraphMapper ? new OdfParagraphPropertiesMapper(emitter, _styles.Scope) : null;
            Mapper.ParagraphMapper = ParagraphMapper;
            var capture = new OdfPreservationCapture(_styles.Scope, true, PartName);
            var names = new StyleNameMemory(_styles.Scope, PartName);
            Reader = new OdfTextReader(_styles.Scope, OdfStyleSource.Content, capture, names, PartName, new Composite(ParagraphMapper, Mapper));
        }

        public OdfListMapper Mapper { get; }

        public OdfParagraphPropertiesMapper? ParagraphMapper { get; }

        public OdfTextReader Reader { get; }

        public StyleEmissionRun Styles => _styles;

        public string[] Codes => _styles.Codes;

        public TextBody Read(string body)
        {
            string xml = "<office:document-content " + Declarations + " office:version=\"1.4\"><draw:text-box>" + body + "</draw:text-box></office:document-content>";
            using XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)), _styles.Scope, PartName);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "text-box")
                {
                    return Reader.ReadTextBody(reader);
                }
            }

            throw new InvalidOperationException("No text box");
        }

        public void Dispose()
        {
            _styles.Dispose();
        }
    }

    private static string Item(string text, string attributes = "")
    {
        return "<text:list-item" + attributes + "><text:p>" + text + "</text:p></text:list-item>";
    }

    private static string List(string style, string items, string attributes = "")
    {
        return "<text:list text:style-name=\"" + style + "\"" + attributes + ">" + items + "</text:list>";
    }

    private static Bullet.AutoNumber Number(Paragraph paragraph)
    {
        return (Bullet.AutoNumber)paragraph.Properties.Bullet!;
    }

    // ---- Levels and indents ----

    [TestMethod]
    public void BulletLevel_InDefaultMode_PutsTextAfterTheLabelWidth()
    {
        using var run = new Run(BulletStyle);

        TextBody body = run.Read(List("B", Item("a")));

        Paragraph paragraph = body.Paragraphs[0];
        Assert.AreEqual(0, paragraph.Level);
        Assert.AreEqual(new Bullet.Character("-"), paragraph.Properties.Bullet);
        Assert.AreEqual(new Length(324_000), paragraph.Properties.MarginLeft);
        Assert.AreEqual(new Length(-144_000), paragraph.Properties.Indent);
    }

    [TestMethod]
    public void NestedList_UsesTheNextLevelOfTheSurroundingStyle()
    {
        using var run = new Run(BulletStyle);

        TextBody body = run.Read(List("B", "<text:list-item><text:p>a</text:p><text:list>" + Item("b") + "</text:list></text:list-item>"));

        Paragraph inner = body.Paragraphs[1];
        Assert.AreEqual(1, inner.Level);
        Assert.AreEqual(new Bullet.Character("*"), inner.Properties.Bullet);
        Assert.AreEqual(new Length(504_000), inner.Properties.MarginLeft);
        Assert.AreEqual(new Length(-144_000), inner.Properties.Indent);
    }

    [TestMethod]
    public void LabelAlignmentMode_TakesMarginAndIndentFromTheAlignment()
    {
        const string Style =
            "<text:list-style style:name=\"A\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"o\">"
            + "<style:list-level-properties text:list-level-position-and-space-mode=\"label-alignment\">"
            + "<style:list-level-label-alignment text:label-followed-by=\"listtab\" fo:margin-left=\"1cm\" fo:text-indent=\"-0.5cm\"/>"
            + "</style:list-level-properties></text:list-level-style-bullet></text:list-style>";
        using var run = new Run(Style);

        Paragraph paragraph = run.Read(List("A", Item("a"))).Paragraphs[0];

        Assert.AreEqual(new Length(360_000), paragraph.Properties.MarginLeft);
        Assert.AreEqual(new Length(-180_000), paragraph.Properties.Indent);
    }

    [TestMethod]
    public void ParagraphMargin_OverridesTheListLevelMargin()
    {
        const string Styles =
            "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:paragraph-properties fo:margin-left=\"2cm\"/></style:style>";
        using var run = new Run(BulletStyle + Styles, paragraphMapper: true);

        Paragraph paragraph = run.Read(List("B", "<text:list-item><text:p text:style-name=\"P1\">a</text:p></text:list-item>")).Paragraphs[0];

        Assert.AreEqual(new Length(720_000), paragraph.Properties.MarginLeft);
        Assert.AreEqual(new Length(-144_000), paragraph.Properties.Indent);
    }

    [TestMethod]
    public void ParagraphMarginOfZero_LeavesTheTextWhereTheListPutsIt()
    {
        // LibreOffice writes these zeros for every paragraph of a list.
        const string Styles =
            "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:paragraph-properties fo:margin-left=\"0cm\" fo:text-indent=\"0cm\"/></style:style>";
        using var run = new Run(BulletStyle + Styles, paragraphMapper: true);

        Paragraph paragraph = run.Read(List("B", "<text:list-item><text:p text:style-name=\"P1\">a</text:p></text:list-item>")).Paragraphs[0];

        Assert.AreEqual(new Length(324_000), paragraph.Properties.MarginLeft);
        Assert.AreEqual(new Length(-144_000), paragraph.Properties.Indent);
    }

    [TestMethod]
    public void ListLevelTen_IsWrittenAsTheNinthAndReported()
    {
        using var run = new Run(BulletStyle);
        string body = "<text:p>x</text:p>";
        for (int depth = 0; depth < 10; depth++)
        {
            body = "<text:list><text:list-item>" + (depth == 9 ? "<text:p>deep</text:p>" : string.Empty) + "@</text:list-item></text:list>";
        }

        string nested = "<text:p>deep</text:p>";
        for (int depth = 0; depth < 10; depth++)
        {
            nested = "<text:list><text:list-item>" + nested + "</text:list-item></text:list>";
        }

        TextBody result = run.Read(nested.Replace("<text:list>", "<text:list text:style-name=\"B\">", StringComparison.Ordinal));

        Assert.AreEqual(8, result.Paragraphs[0].Level);
        CollectionAssert.Contains(run.Codes, "PS2326");
        Assert.IsNotNull(body);
    }

    [TestMethod]
    public void ListLevelOfTheStyle_FollowsTheDepthUpToTen()
    {
        string levels = string.Concat(Enumerable.Range(1, 10).Select(static level =>
            "<text:list-level-style-bullet text:level=\"" + level + "\" text:bullet-char=\"" + (char)('a' + level - 1) + "\"/>"));
        using var run = new Run("<text:list-style style:name=\"T\">" + levels + "</text:list-style>");

        string nested = "<text:p>deep</text:p>";
        for (int depth = 0; depth < 10; depth++)
        {
            nested = "<text:list text:style-name=\"T\"><text:list-item>" + nested + "</text:list-item></text:list>";
        }

        TextBody body = run.Read(nested);

        // The tenth level of the style (j) is the one of the paragraph at depth 10, which the model holds as its ninth level.
        Assert.AreEqual(8, body.Paragraphs[0].Level);
        Assert.AreEqual(new Bullet.Character("j"), body.Paragraphs[0].Properties.Bullet);
    }

    [TestMethod]
    public void ListHeader_HasNoBullet_AndOnlyTheFirstParagraphOfAnItemHasTheLabel()
    {
        using var run = new Run(BulletStyle);

        TextBody body = run.Read(
            List("B", "<text:list-header><text:p>H</text:p></text:list-header><text:list-item><text:p>one</text:p><text:p>two</text:p></text:list-item>"));

        Assert.AreEqual(new Bullet.None(), body.Paragraphs[0].Properties.Bullet);
        Assert.AreEqual(new Bullet.Character("-"), body.Paragraphs[1].Properties.Bullet);
        Assert.AreEqual(new Bullet.None(), body.Paragraphs[2].Properties.Bullet);
        Assert.AreEqual(new Length(324_000), body.Paragraphs[2].Properties.MarginLeft);
        Assert.AreEqual(Length.Zero, body.Paragraphs[2].Properties.Indent);
    }

    [TestMethod]
    public void StyleOverride_ReplacesTheListStyleOfOneItem()
    {
        using var run = new Run(BulletStyle + NumberedStyle);

        TextBody body = run.Read(List("B", Item("a") + Item("b", " text:style-override=\"N\"")));

        Assert.AreEqual(new Bullet.Character("-"), body.Paragraphs[0].Properties.Bullet);
        // The item is the second of its list, whatever its style: its number is 2 (the bullet before it ended the sequence of the model).
        Assert.AreEqual(new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 2), body.Paragraphs[1].Properties.Bullet);
    }

    [TestMethod]
    public void ParagraphStyleListName_IsTheStyleOfAListThatNamesNone()
    {
        const string Styles = "<style:style style:name=\"PL\" style:family=\"paragraph\" style:list-style-name=\"B\"/>";
        using var run = new Run(BulletStyle + Styles);

        Paragraph paragraph = run.Read("<text:list><text:list-item><text:p text:style-name=\"PL\">a</text:p></text:list-item></text:list>").Paragraphs[0];

        Assert.AreEqual(new Bullet.Character("-"), paragraph.Properties.Bullet);
    }

    [TestMethod]
    public void BulletFormatting_MapsColorSizeAndFont()
    {
        const string Style =
            "<text:list-style style:name=\"F\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"o\" text:bullet-relative-size=\"45%\">"
            + "<style:list-level-properties text:space-before=\"0cm\" text:min-label-width=\"0.5cm\"/>"
            + "<style:text-properties fo:color=\"#ff0000\" fo:font-family=\"Wingdings\"/></text:list-level-style-bullet></text:list-style>";
        using var run = new Run(Style);

        ParagraphProperties properties = run.Read(List("F", Item("a"))).Paragraphs[0].Properties;

        Assert.AreEqual(new BulletSize.Percent(new Ratio(45_000)), properties.BulletSize);
        Assert.IsInstanceOfType<BulletColor.Explicit>(properties.BulletColor);
        Assert.IsInstanceOfType<BulletTypeface.Explicit>(properties.BulletFont);
    }

    [TestMethod]
    public void ImageLevel_FallsBackToABulletCharacterAndIsReported()
    {
        const string Style =
            "<text:list-style style:name=\"I\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"><text:list-level-style-image text:level=\"1\" xlink:href=\"Pictures/b.png\">"
            + "<style:list-level-properties text:space-before=\"0cm\" text:min-label-width=\"0.5cm\" fo:width=\"0.4cm\" fo:height=\"0.4cm\"/>"
            + "</text:list-level-style-image></text:list-style>";
        using var run = new Run(Style);

        Paragraph paragraph = run.Read(List("I", Item("a"))).Paragraphs[0];

        Assert.AreEqual(new Bullet.Character(OdfListMapper.FallbackBulletCharacter), paragraph.Properties.Bullet);
        CollectionAssert.Contains(run.Codes, "PS2326");
    }

    [TestMethod]
    public void DisplayLevelsAboveOne_IsApproximated()
    {
        const string Style =
            "<text:list-style style:name=\"D\"><text:list-level-style-number text:level=\"2\" style:num-format=\"1\" text:display-levels=\"2\"/></text:list-style>";
        using var run = new Run(Style);

        Paragraph paragraph = run.Read("<text:list text:style-name=\"D\"><text:list-item><text:list>" + Item("a") + "</text:list></text:list-item></text:list>").Paragraphs[0];

        Assert.AreEqual(1, paragraph.Level);
        CollectionAssert.Contains(run.Codes, "PS2326");
    }

    [TestMethod]
    public void EmptyNumberFormat_HasNoLabel()
    {
        const string Style = "<text:list-style style:name=\"E\"><text:list-level-style-number text:level=\"1\" style:num-format=\"\"/></text:list-style>";
        using var run = new Run(Style);

        Paragraph paragraph = run.Read(List("E", Item("a"))).Paragraphs[0];

        Assert.AreEqual(new Bullet.None(), paragraph.Properties.Bullet);
    }

    [TestMethod]
    public void MissingListStyle_ReportsAndLeavesTheParagraph()
    {
        using var run = new Run(string.Empty);

        Paragraph paragraph = run.Read(List("Nope", Item("a"))).Paragraphs[0];

        Assert.IsNull(paragraph.Properties.Bullet);
        Assert.AreEqual(1, run.Codes.Count(static code => code == "PS2306"));
    }

    [TestMethod]
    public void InheritedBullet_IsNotDeclaredAgain()
    {
        using var run = new Run(BulletStyle);
        var inherited = new ParagraphProperties
        {
            Bullet = new Bullet.Character("-"),
            MarginLeft = new Length(324_000),
            Indent = new Length(-144_000),
        };
        run.Mapper.InheritedLevel = _ => inherited;

        ParagraphProperties properties = run.Read(List("B", Item("a"))).Paragraphs[0].Properties;

        Assert.IsNull(properties.Bullet);
        Assert.IsNull(properties.MarginLeft);
        Assert.IsNull(properties.Indent);
    }

    // ---- Numbering ----

    [TestMethod]
    public void NumberedItems_ContinueTheSequenceOfTheModel()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(List("N", Item("a") + Item("b") + Item("c")));

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            Assert.AreEqual(new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 1), paragraph.Properties.Bullet);
        }
    }

    [TestMethod]
    public void StartValueOfTheLevel_IsTheFirstNumber()
    {
        const string Style =
            "<text:list-style style:name=\"S\"><text:list-level-style-number text:level=\"1\" style:num-format=\"1\" style:num-suffix=\".\" text:start-value=\"3\"/></text:list-style>";
        using var run = new Run(Style);

        TextBody body = run.Read(List("S", Item("a") + Item("b")));

        Assert.AreEqual(3, Number(body.Paragraphs[0]).StartAt);
        Assert.AreEqual(3, Number(body.Paragraphs[1]).StartAt);
    }

    [TestMethod]
    public void StartValueOfAnItem_RestartsTheNumberAndTheRestContinueIt()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(List("N", Item("a") + Item("b", " text:start-value=\"5\"") + Item("c")));

        Assert.AreEqual(1, Number(body.Paragraphs[0]).StartAt);
        Assert.AreEqual(5, Number(body.Paragraphs[1]).StartAt);
        Assert.AreEqual(5, Number(body.Paragraphs[2]).StartAt);
    }

    [TestMethod]
    public void ContinueNumbering_AfterAPlainParagraph_DeclaresTheNextNumber()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(
            List("N", Item("a") + Item("b")) + "<text:p>between</text:p>" + List("N", Item("c"), " text:continue-numbering=\"true\""));

        Assert.AreEqual(3, Number(body.Paragraphs[3]).StartAt);
    }

    [TestMethod]
    public void RestartedList_AfterAPlainParagraph_StartsAtOne()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(List("N", Item("a") + Item("b")) + "<text:p>between</text:p>" + List("N", Item("c")));

        Assert.AreEqual(1, Number(body.Paragraphs[3]).StartAt);
        Assert.AreEqual(0, run.Codes.Count(static code => code == "PS2326"));
    }

    [TestMethod]
    public void RestartRightBehindTheSameScheme_CannotBeExpressedAndIsReported()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(List("N", Item("a") + Item("b")) + List("N", Item("c")));

        Assert.AreEqual(1, Number(body.Paragraphs[2]).StartAt);
        CollectionAssert.Contains(run.Codes, "PS2326");
    }

    [TestMethod]
    public void RestartWithAnotherStart_RightBehindTheSameScheme_IsExpressed()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(List("N", Item("a") + Item("b")) + List("N", Item("c", " text:start-value=\"7\"")));

        Assert.AreEqual(7, Number(body.Paragraphs[2]).StartAt);
        Assert.AreEqual(0, run.Codes.Count(static code => code == "PS2326"));
    }

    [TestMethod]
    public void ContinueList_TakesUpTheNumberingOfTheListWithThatId()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(
            List("N", Item("a") + Item("b"), " xml:id=\"first\"") + "<text:p>between</text:p>" + List("N", Item("c"), " text:continue-list=\"first\""));

        Assert.AreEqual(3, Number(body.Paragraphs[3]).StartAt);
    }

    [TestMethod]
    public void ContinueList_WithAnUnknownId_StartsOver()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(List("N", Item("a")) + "<text:p>between</text:p>" + List("N", Item("c"), " text:continue-list=\"nobody\""));

        Assert.AreEqual(1, Number(body.Paragraphs[2]).StartAt);
    }

    [TestMethod]
    public void HeaderBetweenNumberedItems_DoesNotCountAndTheSequenceContinues()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(List("N", Item("a") + "<text:list-header><text:p>H</text:p></text:list-header>" + Item("b")));

        // The header is a visible paragraph without a number at its level: it ends the model's sequence, so "b" has to restart at 2.
        Assert.AreEqual(1, Number(body.Paragraphs[0]).StartAt);
        Assert.AreEqual(2, Number(body.Paragraphs[2]).StartAt);
    }

    [TestMethod]
    public void NestedNumberedLists_NumberEachLevelOnItsOwn()
    {
        const string Style =
            "<text:list-style style:name=\"M\">"
            + "<text:list-level-style-number text:level=\"1\" style:num-format=\"1\" style:num-suffix=\".\"/>"
            + "<text:list-level-style-number text:level=\"2\" style:num-format=\"a\" style:num-suffix=\")\"/></text:list-style>";
        using var run = new Run(Style);

        TextBody body = run.Read(
            List("M", "<text:list-item><text:p>1</text:p><text:list>" + Item("a") + Item("b") + "</text:list></text:list-item>" + Item("2")));

        Assert.AreEqual(new Bullet.AutoNumber(AutoNumberScheme.AlphaLcParenR, 1), body.Paragraphs[1].Properties.Bullet);
        Assert.AreEqual(new Bullet.AutoNumber(AutoNumberScheme.AlphaLcParenR, 1), body.Paragraphs[2].Properties.Bullet);
        // The nested paragraphs have their own level: the sequence of the outer list goes on across them.
        Assert.AreEqual(1, Number(body.Paragraphs[3]).StartAt);
    }

    [TestMethod]
    public void NumbersAbove32767_AreClampedAndReported()
    {
        using var run = new Run(NumberedStyle);

        TextBody body = run.Read(List("N", Item("a", " text:start-value=\"40000\"")));

        Assert.AreEqual(32767, Number(body.Paragraphs[0]).StartAt);
        CollectionAssert.Contains(run.Codes, "PS2326");
    }

    // ---- Master outline lists ----

    [TestMethod]
    public void OutlineStyle_MapsTheListStyleOntoTheBodyLevel()
    {
        const string Styles =
            "<office:styles><style:style style:name=\"outline2\" style:family=\"presentation\">"
            + "<text:list-style><text:list-level-style-bullet text:level=\"2\" text:bullet-char=\"#\" text:bullet-relative-size=\"80%\">"
            + "<style:list-level-properties text:list-level-position-and-space-mode=\"label-alignment\">"
            + "<style:list-level-label-alignment fo:margin-left=\"2cm\" fo:text-indent=\"-1cm\"/></style:list-level-properties>"
            + "</text:list-level-style-bullet></text:list-style></style:style></office:styles>";
        using var run = new Run(string.Empty, stylesBody: Styles);
        Assert.IsTrue(run.Styles.Index.TryFindCommon("presentation", "outline2", out OdfStyle style));
        var target = new ListStyle();

        int count = run.Mapper.ApplyOutlineStyles([null, style, null, null, null, null, null, null, null], target);

        Assert.AreEqual(1, count);
        ParagraphProperties level = target.GetOrCreateLevel(1);
        Assert.AreEqual(new Bullet.Character("#"), level.Bullet);
        Assert.AreEqual(new BulletSize.Percent(new Ratio(80_000)), level.BulletSize);
        Assert.AreEqual(new Length(720_000), level.MarginLeft);
        Assert.AreEqual(new Length(-360_000), level.Indent);
    }

    // ---- Table 5.8 ----

    public static IEnumerable<object[]> TableRows =>
    [
        ["1", "", "", AutoNumberScheme.ArabicPlain],
        ["1", "", ".", AutoNumberScheme.ArabicPeriod],
        ["1", "", ")", AutoNumberScheme.ArabicParenR],
        ["1", "(", ")", AutoNumberScheme.ArabicParenBoth],
        ["a", "", ".", AutoNumberScheme.AlphaLcPeriod],
        ["a", "", ")", AutoNumberScheme.AlphaLcParenR],
        ["a", "(", ")", AutoNumberScheme.AlphaLcParenBoth],
        ["A", "", ".", AutoNumberScheme.AlphaUcPeriod],
        ["A", "", ")", AutoNumberScheme.AlphaUcParenR],
        ["A", "(", ")", AutoNumberScheme.AlphaUcParenBoth],
        ["i", "", ".", AutoNumberScheme.RomanLcPeriod],
        ["i", "", ")", AutoNumberScheme.RomanLcParenR],
        ["i", "(", ")", AutoNumberScheme.RomanLcParenBoth],
        ["I", "", ".", AutoNumberScheme.RomanUcPeriod],
        ["I", "", ")", AutoNumberScheme.RomanUcParenR],
        ["I", "(", ")", AutoNumberScheme.RomanUcParenBoth],
        ["\u2460", "", "", AutoNumberScheme.CircleNumDbPlain],
        ["\u2776", "", "", AutoNumberScheme.CircleNumWdBlackPlain],
        ["\u2780", "", "", AutoNumberScheme.CircleNumWdWhitePlain],
        ["\uFF11", "", "", AutoNumberScheme.ArabicDbPlain],
        ["\uFF11", "", "\uFF0E", AutoNumberScheme.ArabicDbPeriod],
        ["\uFF11", "", ".", AutoNumberScheme.ArabicDbPeriod],
        ["\u4E00", "", "", AutoNumberScheme.Ea1ChsPlain],
        ["\u4E00", "", ".", AutoNumberScheme.Ea1ChsPeriod],
        ["\u4E00", "", "\uFF0E", AutoNumberScheme.Ea1JpnChsDbPeriod],
        ["\u05D0", "", "-", AutoNumberScheme.Hebrew2Minus],
        ["\u0623, \u0628, \u062A, ...", "", "-", AutoNumberScheme.Arabic1Minus],
        ["\u0623, \u0628, \u062C, ...", "", "-", AutoNumberScheme.Arabic2Minus],
        ["\u0E01", "", ".", AutoNumberScheme.ThaiAlphaPeriod],
        ["\u0E01", "", ")", AutoNumberScheme.ThaiAlphaParenR],
        ["\u0E01", "(", ")", AutoNumberScheme.ThaiAlphaParenBoth],
        ["\u0E51", "", ".", AutoNumberScheme.ThaiNumPeriod],
        ["\u0E51", "", ")", AutoNumberScheme.ThaiNumParenR],
        ["\u0E51", "(", ")", AutoNumberScheme.ThaiNumParenBoth],
        ["\u0915", "", ".", AutoNumberScheme.HindiAlphaPeriod],
        ["\u0905", "", ".", AutoNumberScheme.HindiAlpha1Period],
        ["\u0967", "", ".", AutoNumberScheme.HindiNumPeriod],
        ["\u0967", "", ")", AutoNumberScheme.HindiNumParenR],
    ];

    [TestMethod]
    [DynamicData(nameof(TableRows))]
    public void FromOdf_MapsEachRowOfTable58(string format, string prefix, string suffix, AutoNumberScheme expected)
    {
        NumberFormatMapping mapping = NumberFormatMap.FromOdf(format, prefix, suffix);

        Assert.AreEqual(expected, mapping.Scheme);
        Assert.IsFalse(mapping.Approximated);
    }

    [TestMethod]
    [DynamicData(nameof(TableRows))]
    public void ToOdf_IsTheInverseOfFromOdf(string format, string prefix, string suffix, AutoNumberScheme expected)
    {
        _ = format;
        _ = prefix;
        _ = suffix;

        Assert.IsTrue(NumberFormatMap.TryToOdf(expected, out OdfNumberFormat reverse, out bool exact));

        Assert.IsTrue(exact);
        NumberFormatMapping back = NumberFormatMap.FromOdf(reverse.Format, reverse.Prefix, reverse.Suffix);
        Assert.AreEqual(expected, back.Scheme);
        Assert.IsFalse(back.Approximated);
    }

    [TestMethod]
    public void EverySchemeOfTheModel_HasARow_AndTheForwardLookupInvertsTheReverse()
    {
        foreach (AutoNumberScheme scheme in Enum.GetValues<AutoNumberScheme>())
        {
            if (scheme == AutoNumberScheme.Unknown)
            {
                Assert.IsFalse(NumberFormatMap.TryToOdf(scheme, out _, out _));
                continue;
            }

            Assert.IsTrue(NumberFormatMap.TryToOdf(scheme, out OdfNumberFormat format, out bool exact), scheme.ToString());
            AutoNumberScheme forward = NumberFormatMap.FromOdf(format.Format, format.Prefix, format.Suffix).Scheme;
            if (exact)
            {
                Assert.AreEqual(scheme, forward, scheme.ToString());
            }
            else
            {
                // The traditional Chinese and the Japanese-Korean schemes read back as the schemes that ODF cannot tell from them.
                Assert.AreNotEqual(scheme, forward);
            }
        }

        Assert.IsTrue(NumberFormatMap.Schemes.Count >= 40);
    }

    [TestMethod]
    public void UnknownFormat_IsArabicPeriodAndApproximated()
    {
        NumberFormatMapping mapping = NumberFormatMap.FromOdf("\u0F21", string.Empty, ".");

        Assert.AreEqual(AutoNumberScheme.ArabicPeriod, mapping.Scheme);
        Assert.IsTrue(mapping.Approximated);
    }

    [TestMethod]
    public void FormatWithoutAPlainForm_TakesThePeriodFormAndIsApproximated()
    {
        NumberFormatMapping mapping = NumberFormatMap.FromOdf("a", string.Empty, string.Empty);

        Assert.AreEqual(AutoNumberScheme.AlphaLcPeriod, mapping.Scheme);
        Assert.IsTrue(mapping.Approximated);
    }

    [TestMethod]
    public void EmptyFormat_IsRecognised()
    {
        Assert.IsTrue(NumberFormatMap.IsEmpty(null));
        Assert.IsTrue(NumberFormatMap.IsEmpty(string.Empty));
        Assert.IsFalse(NumberFormatMap.IsEmpty("1"));
    }
}
