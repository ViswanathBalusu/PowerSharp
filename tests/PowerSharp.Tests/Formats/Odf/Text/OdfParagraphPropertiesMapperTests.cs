// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Text;

/// <summary>
/// Tests of <see cref="PowerSharp.Formats.Odf.Text.OdfParagraphPropertiesMapper"/> (T23.08.03, FR-ODP-195): alignment against the writing direction,
/// margins, indent, spacing, the three kinds of line height, tab stops made relative to the text box, writing mode, punctuation and line-break rules.
/// The expected EMU values are worked out by hand (1 cm is 360000 EMU, 1 pt is 12700 EMU).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-195")]
public sealed class OdfParagraphPropertiesMapperTests
{
    private static string Style(string paragraphProperties, string textProperties = "")
    {
        return "<style:style style:name=\"P\" style:family=\"paragraph\"><style:paragraph-properties " + paragraphProperties + "/>"
            + (textProperties.Length == 0 ? string.Empty : "<style:text-properties " + textProperties + "/>") + "</style:style>";
    }

    private static string StyleWithChildren(string attributes, string children)
    {
        return "<style:style style:name=\"P\" style:family=\"paragraph\"><style:paragraph-properties " + attributes + ">" + children
            + "</style:paragraph-properties></style:style>";
    }

    private static ParagraphProperties Read(OdfListMapperTests.Run run, string text = "a")
    {
        return run.Read("<text:p text:style-name=\"P\">" + text + "</text:p>").Paragraphs[0].Properties;
    }

    private static ParagraphProperties ReadStyle(string style, out string[] codes, string textProperties = "")
    {
        using var run = new OdfListMapperTests.Run(style + textProperties, paragraphMapper: true);
        ParagraphProperties properties = Read(run);
        codes = run.Codes;
        return properties;
    }

    [TestMethod]
    [DataRow("left", TextAlignment.Left)]
    [DataRow("right", TextAlignment.Right)]
    [DataRow("center", TextAlignment.Center)]
    [DataRow("justify", TextAlignment.Justify)]
    [DataRow("start", TextAlignment.Left)]
    [DataRow("end", TextAlignment.Right)]
    public void Alignment_InALeftToRightParagraph(string value, TextAlignment expected)
    {
        ParagraphProperties properties = ReadStyle(Style("fo:text-align=\"" + value + "\""), out _);

        Assert.AreEqual(expected, properties.Alignment);
    }

    [TestMethod]
    [DataRow("start", TextAlignment.Right)]
    [DataRow("end", TextAlignment.Left)]
    [DataRow("left", TextAlignment.Left)]
    [DataRow("center", TextAlignment.Center)]
    public void Alignment_InARightToLeftParagraph_StartIsTheRightEdge(string value, TextAlignment expected)
    {
        ParagraphProperties properties = ReadStyle(Style("fo:text-align=\"" + value + "\" style:writing-mode=\"rl-tb\""), out _);

        Assert.AreEqual(expected, properties.Alignment);
        Assert.AreEqual(true, properties.RightToLeft);
    }

    [TestMethod]
    public void AlignmentWithoutAnyValue_FollowsTheWritingModeOfTheStyle()
    {
        ParagraphProperties properties = ReadStyle(Style("style:writing-mode=\"rl-tb\""), out _);

        Assert.AreEqual(TextAlignment.Right, properties.Alignment);
    }

    [TestMethod]
    public void TextAlignLastJustify_MakesTheParagraphDistributed()
    {
        ParagraphProperties properties = ReadStyle(Style("fo:text-align=\"justify\" fo:text-align-last=\"justify\""), out _);

        Assert.AreEqual(TextAlignment.Distributed, properties.Alignment);
    }

    [TestMethod]
    public void TextAlignLastCenter_HasNoCounterpartAndIsReported()
    {
        ParagraphProperties properties = ReadStyle(Style("fo:text-align=\"justify\" fo:text-align-last=\"center\""), out string[] codes);

        Assert.AreEqual(TextAlignment.Justify, properties.Alignment);
        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void MarginsAndIndent_AreLengthsInEmu()
    {
        ParagraphProperties properties = ReadStyle(Style("fo:margin-left=\"1cm\" fo:margin-right=\"0.5cm\" fo:text-indent=\"-0.25cm\""), out string[] codes);

        Assert.AreEqual(new Length(360_000), properties.MarginLeft);
        Assert.AreEqual(new Length(180_000), properties.MarginRight);
        Assert.AreEqual(new Length(-90_000), properties.Indent);
        Assert.AreEqual(0, codes.Length);
    }

    [TestMethod]
    public void PercentageMargin_IsReportedAndNotDeclared()
    {
        ParagraphProperties properties = ReadStyle(Style("fo:margin-left=\"10%\""), out string[] codes);

        Assert.IsNull(properties.MarginLeft);
        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void NegativeMargin_IsClampedToZeroAndReported()
    {
        ParagraphProperties properties = ReadStyle(Style("fo:margin-left=\"-1cm\""), out string[] codes);

        Assert.AreEqual(Length.Zero, properties.MarginLeft);
        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void SpaceAboveAndBelow_ArePoints()
    {
        ParagraphProperties properties = ReadStyle(Style("fo:margin-top=\"12pt\" fo:margin-bottom=\"6pt\""), out _);

        Assert.AreEqual(TextSpacing.FromPoints(new Length(152_400)), properties.SpaceBefore);
        Assert.AreEqual(TextSpacing.FromPoints(new Length(76_200)), properties.SpaceAfter);
    }

    [TestMethod]
    public void LineHeight_PercentLengthAndNormal()
    {
        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(150_000)), ReadStyle(Style("fo:line-height=\"150%\""), out _).LineSpacing);
        Assert.AreEqual(TextSpacing.FromPoints(new Length(228_600)), ReadStyle(Style("fo:line-height=\"18pt\""), out _).LineSpacing);
        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(100_000)), ReadStyle(Style("fo:line-height=\"normal\""), out _).LineSpacing);
    }

    [TestMethod]
    public void LineHeightAtLeast_IsTakenAsExactAndReported()
    {
        ParagraphProperties properties = ReadStyle(Style("style:line-height-at-least=\"20pt\""), out string[] codes);

        Assert.AreEqual(TextSpacing.FromPoints(new Length(254_000)), properties.LineSpacing);
        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void LineSpacing_IsAPercentageOfALineOfTwelveTenthsOfTheFontSize()
    {
        // A 10 pt font has a 12 pt line; 3 pt of extra space make 15 pt, which is 125 percent.
        ParagraphProperties properties = ReadStyle(Style("style:line-spacing=\"3pt\"", "fo:font-size=\"10pt\""), out string[] codes);

        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(125_000)), properties.LineSpacing);
        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void LineHeight_WinsOverTheOtherTwo()
    {
        ParagraphProperties properties = ReadStyle(Style("fo:line-height=\"200%\" style:line-height-at-least=\"20pt\" style:line-spacing=\"3pt\""), out _);

        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(200_000)), properties.LineSpacing);
    }

    [TestMethod]
    public void TabStops_AreMadeRelativeToTheTextBox()
    {
        string style = StyleWithChildren(
            "fo:margin-left=\"1cm\"",
            "<style:tab-stops><style:tab-stop style:position=\"1cm\"/><style:tab-stop style:position=\"2cm\" style:type=\"center\"/>"
            + "<style:tab-stop style:position=\"3cm\" style:type=\"right\"/><style:tab-stop style:position=\"4cm\" style:type=\"char\" style:char=\".\"/></style:tab-stops>");

        ParagraphProperties properties = ReadStyle(style, out string[] codes);

        IReadOnlyList<TabStop> stops = properties.TabStops!;
        Assert.AreEqual(4, stops.Count);
        Assert.AreEqual(new TabStop(new Length(720_000), TabAlignment.Left), stops[0]);
        Assert.AreEqual(new TabStop(new Length(1_080_000), TabAlignment.Center), stops[1]);
        Assert.AreEqual(new TabStop(new Length(1_440_000), TabAlignment.Right), stops[2]);
        Assert.AreEqual(new TabStop(new Length(1_800_000), TabAlignment.Decimal), stops[3]);
        Assert.AreEqual(0, codes.Length);
    }

    [TestMethod]
    public void TabStops_WithoutAMargin_StayWhereTheyAre()
    {
        string style = StyleWithChildren(string.Empty, "<style:tab-stops><style:tab-stop style:position=\"2cm\"/></style:tab-stops>");

        ParagraphProperties properties = ReadStyle(style, out _);

        Assert.AreEqual(new TabStop(new Length(720_000), TabAlignment.Left), properties.TabStops![0]);
    }

    [TestMethod]
    public void TabStopLeaderAndOtherCharacter_AreReported()
    {
        string style = StyleWithChildren(
            string.Empty,
            "<style:tab-stops><style:tab-stop style:position=\"2cm\" style:leader-style=\"dotted\" style:leader-text=\".\"/>"
            + "<style:tab-stop style:position=\"3cm\" style:type=\"char\" style:char=\",\"/></style:tab-stops>");

        ParagraphProperties properties = ReadStyle(style, out string[] codes);

        Assert.AreEqual(2, properties.TabStops!.Count);
        Assert.AreEqual(TabAlignment.Decimal, properties.TabStops[1].Alignment);
        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void EmptyTabStops_DeclareAnEmptyList()
    {
        ParagraphProperties properties = ReadStyle(StyleWithChildren(string.Empty, "<style:tab-stops/>"), out _);

        Assert.IsNotNull(properties.TabStops);
        Assert.AreEqual(0, properties.TabStops.Count);
    }

    [TestMethod]
    public void TabStopDistance_IsTheDefaultTabSize()
    {
        ParagraphProperties properties = ReadStyle(Style("style:tab-stop-distance=\"1.25cm\""), out _);

        Assert.AreEqual(new Length(450_000), properties.DefaultTabSize);
    }

    [TestMethod]
    [DataRow("lr-tb", false)]
    [DataRow("lr", false)]
    [DataRow("rl-tb", true)]
    [DataRow("rl", true)]
    public void WritingMode_SetsTheDirection(string value, bool expected)
    {
        ParagraphProperties properties = ReadStyle(Style("style:writing-mode=\"" + value + "\""), out string[] codes);

        Assert.AreEqual(expected, properties.RightToLeft);
        Assert.AreEqual(0, codes.Length);
    }

    [TestMethod]
    public void VerticalWritingMode_IsReportedAndNotDeclared()
    {
        ParagraphProperties properties = ReadStyle(Style("style:writing-mode=\"tb-rl\""), out string[] codes);

        Assert.IsNull(properties.RightToLeft);
        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void PageWritingMode_DeclaresNothing()
    {
        ParagraphProperties properties = ReadStyle(Style("style:writing-mode=\"page\""), out string[] codes);

        Assert.IsNull(properties.RightToLeft);
        Assert.AreEqual(0, codes.Length);
    }

    [TestMethod]
    public void PunctuationWrapAndLineBreak_MapToTheFlags()
    {
        ParagraphProperties hanging = ReadStyle(Style("style:punctuation-wrap=\"hanging\" style:line-break=\"strict\""), out _);
        ParagraphProperties simple = ReadStyle(Style("style:punctuation-wrap=\"simple\" style:line-break=\"normal\""), out _);

        Assert.AreEqual(true, hanging.HangingPunctuation);
        Assert.AreEqual(true, hanging.EastAsianLineBreak);
        Assert.AreEqual(false, simple.HangingPunctuation);
        Assert.AreEqual(false, simple.EastAsianLineBreak);
    }

    [TestMethod]
    public void InvalidValue_IsReportedAndIgnored()
    {
        ParagraphProperties properties = ReadStyle(Style("fo:text-align=\"sideways\" fo:margin-left=\"wide\""), out string[] codes);

        Assert.IsNull(properties.Alignment);
        Assert.IsNull(properties.MarginLeft);
        CollectionAssert.Contains(codes, "PS2308");
    }

    [TestMethod]
    public void ListLevel_MovesTheTabStopsWithTheMargin()
    {
        string style = StyleWithChildren(string.Empty, "<style:tab-stops><style:tab-stop style:position=\"1cm\"/></style:tab-stops>");
        using var run = new OdfListMapperTests.Run(OdfListMapperTests.BulletStyle + style, paragraphMapper: true);

        TextBody body = run.Read("<text:list text:style-name=\"B\"><text:list-item><text:p text:style-name=\"P\">a</text:p></text:list-item></text:list>");

        ParagraphProperties properties = body.Paragraphs[0].Properties;
        Assert.AreEqual(new Length(324_000), properties.MarginLeft);
        Assert.AreEqual(new TabStop(new Length(684_000), TabAlignment.Left), properties.TabStops![0]);
    }

    [TestMethod]
    public void InheritedValues_AreNotDeclaredAgain()
    {
        const string Inherited =
            "<style:style style:name=\"Q\" style:family=\"paragraph\"><style:paragraph-properties fo:text-align=\"center\"/></style:style>";
        using var run = new OdfListMapperTests.Run(Style("fo:text-align=\"center\" fo:margin-left=\"1cm\"") + Inherited, paragraphMapper: true);
        Assert.IsTrue(run.Styles.Index.TryFind(OdfStyleFamily.Paragraph, "Q", OdfStyleSource.Content, out OdfStyle placeholder));
        run.ParagraphMapper!.Inherited = OdfStyleLayers.Create(run.Styles.Resolver, run.Styles.Index).WithChain(placeholder);

        ParagraphProperties properties = Read(run);

        Assert.IsNull(properties.Alignment);
        Assert.AreEqual(new Length(360_000), properties.MarginLeft);
    }
}
