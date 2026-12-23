// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Text boxes: the XML that is saved, and where a slide draws them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class TextBoxBuilderTests
{
    private const int Emu = 12700;
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    [TestMethod]
    [Requirement("SR-IMP-011")]
    [Requirement("SR-IMP-013")]
    [Requirement("SR-IMP-019")]
    [Requirement("FR-IMP-317")]
    public void ALine_HasTheXmlOfTheSpecification()
    {
        using TextPage page = new TextPage().Font("H", "Helvetica").Raw("1 0 0 rg").Text(100, 200, 20, "One line", "H");

        XElement shape = Shape(page);

        string id = shape.Descendants(s_p + "cNvPr").Single().Attribute("id")!.Value;
        Assert.AreEqual("TextBox " + id, shape.Descendants(s_p + "cNvPr").Single().Attribute("name")!.Value);
        Assert.AreEqual("1", shape.Descendants(s_p + "cNvSpPr").Single().Attribute("txBox")!.Value);
        XElement properties = shape.Element(s_p + "spPr")!;
        Assert.AreEqual("xfrm prstGeom noFill ln", string.Join(' ', properties.Elements().Select(static element => element.Name.LocalName)));
        Assert.AreEqual("noFill", properties.Element(s_a + "ln")!.Elements().Single().Name.LocalName);

        // Eight characters of which one is a space, and 2 % of the size.
        Assert.AreEqual(((7 * 10) + 5 + 0.4) * Emu, (double)properties.Descendants(s_a + "ext").Single().Attribute("cx")!, 1);
        Assert.AreEqual(100 * Emu, (double)properties.Descendants(s_a + "off").Single().Attribute("x")!, 1);
        Assert.AreEqual("wrap=none lIns=0 tIns=0 rIns=0 bIns=0 rtlCol=0 anchor=t", Attributes(shape.Descendants(s_a + "bodyPr").Single()));
        Assert.AreEqual("noAutofit", shape.Descendants(s_a + "bodyPr").Single().Elements().Single().Name.LocalName);
        XElement run = shape.Descendants(s_a + "r").Single();
        Assert.AreEqual("One line", run.Element(s_a + "t")!.Value);
        Assert.AreEqual("sz=2000 b=0 i=0 dirty=0", Attributes(run.Element(s_a + "rPr")!));
        Assert.AreEqual("solidFill latin", string.Join(' ', run.Element(s_a + "rPr")!.Elements().Select(static element => element.Name.LocalName)));
        Assert.AreEqual("FF0000", run.Descendants(s_a + "srgbClr").Single().Attribute("val")!.Value);
    }

    [TestMethod]
    [Requirement("SR-IMP-012")]
    public void Paragraphs_HaveTheXmlOfTheSpecification()
    {
        using TextPage page = new TextPage()
            .Lines(50, 100, 10, 14, "nine words are in this one line of a text", "which goes on in the next line of the te", "and ends here")
            .Text(50, 146, 10, "\u2022").Text(70, 146, 10, "an item")
            .Text(70, 160, 10, "(c)").Text(90, 160, 10, "a deeper item")
            .Text(70, 174, 10, "(d)").Text(90, 174, 10, "and one more");

        XElement[] paragraphs = [.. Shape(page).Descendants(s_a + "p")];

        Assert.AreEqual(4, paragraphs.Length);
        Assert.AreEqual("wrap=square", Attributes(Shape(page).Descendants(s_a + "bodyPr").Single()).Split(' ')[0]);
        Assert.AreEqual("marL=0 indent=0 algn=l rtl=0", Attributes(paragraphs[0].Element(s_a + "pPr")!));
        Assert.AreEqual("1400", paragraphs[0].Descendants(s_a + "lnSpc").Single().Element(s_a + "spcPts")!.Attribute("val")!.Value);
        Assert.AreEqual("nine words are in this one line of a text which goes on in the next line of the te and ends here", paragraphs[0].Value);
        Assert.AreEqual("marL=254000 indent=-254000 algn=l rtl=0", Attributes(paragraphs[1].Element(s_a + "pPr")!));
        Assert.AreEqual("\u2022", paragraphs[1].Descendants(s_a + "buChar").Single().Attribute("char")!.Value);
        Assert.AreEqual(1, paragraphs[1].Descendants(s_a + "buFont").Count());
        Assert.AreEqual("an item", paragraphs[1].Value);

        // The pitch from the paragraph above is 18 instead of 14.
        Assert.AreEqual(400, (int)paragraphs[1].Descendants(s_a + "spcBef").Single().Element(s_a + "spcPts")!.Attribute("val")!, 5);
        Assert.AreEqual("marL=508000 lvl=1 indent=-254000 algn=l rtl=0", Attributes(paragraphs[2].Element(s_a + "pPr")!));
        Assert.AreEqual("type=alphaLcParenBoth startAt=3", Attributes(paragraphs[2].Descendants(s_a + "buAutoNum").Single()));
    }

    [TestMethod]
    [Requirement("SR-IMP-012")]
    public void TextAfterAList_HasNoBullet()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "\u2022").Text(70, 100, 10, "an item").Text(50, 114, 10, "\u2022").Text(70, 114, 10, "another.").Text(50, 128, 10, "Text that follows it");

        XElement[] properties = [.. Shape(page).Descendants(s_a + "pPr")];

        Assert.AreEqual("1 1 0", string.Join(' ', properties.Select(static element => element.Elements(s_a + "buChar").Count())));
        Assert.AreEqual("marL=0 indent=0 algn=l rtl=0", Attributes(properties[2]));
    }

    [TestMethod]
    [Requirement("SR-IMP-014")]
    public void RunFormats_AreAttributes()
    {
        using TextPage page = new TextPage()
            .Text(50, 100, 10, "mc").Text(60, 96.5, 6.5, "2").Text(68, 100, 10, "is").Fill(68, 101, 10, 0.5)
            .Text(83, 100, 10, "old").Fill(83, 96.7, 15, 0.5).Adjusted(103, 100, 10, "w[-90]i[-90]d[-90]e");

        XElement[] runs = [.. Shape(page).Descendants(s_a + "r")];

        Assert.AreEqual("mc2 is old wide", string.Concat(runs.Select(static run => run.Element(s_a + "t")!.Value)));
        Assert.AreEqual("35000", Property("2", "baseline"));
        Assert.AreEqual("1000", Property("2", "sz"));
        Assert.AreEqual("sng", Property("is", "u"));
        Assert.AreEqual("sngStrike", Property("old", "strike"));
        Assert.AreEqual("90", Property("wide", "spc"));

        string? Property(string text, string name)
        {
            return runs.Single(run => run.Element(s_a + "t")!.Value.Contains(text, StringComparison.Ordinal)).Element(s_a + "rPr")!.Attribute(name)?.Value;
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-322")]
    [DataRow(12.04, "1200")]
    [DataRow(12.06, "1210")]
    [DataRow(0.4, "100")]
    public void Sizes_AreRounded(double size, string expected)
    {
        using TextPage page = new TextPage().Text(50, 100, size, "text");

        Assert.AreEqual(expected, Shape(page).Descendants(s_a + "rPr").Single().Attribute("sz")!.Value);
    }

    [TestMethod]
    [Requirement("FR-IMP-319")]
    public void AnOutline_IsALineAroundTheGlyphs()
    {
        using TextPage page = new TextPage().Raw("1 Tr 2 w 0 0 1 RG").Text(50, 100, 40, "text");

        XElement properties = Shape(page).Descendants(s_a + "rPr").Single();

        Assert.AreEqual("ln noFill latin", string.Join(' ', properties.Elements().Select(static element => element.Name.LocalName)));
        Assert.AreEqual("25400", properties.Element(s_a + "ln")!.Attribute("w")!.Value);
        Assert.AreEqual("0000FF", properties.Descendants(s_a + "srgbClr").Single().Attribute("val")!.Value);
    }

    [TestMethod]
    [Requirement("FR-IMP-319")]
    public void AnAxialShading_IsAGradient()
    {
        // From red at the start of the text to blue at its end.
        const string Pattern = "/Pattern << /P << /PatternType 2 /Shading << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [50 0 90 0] /Extend [true true] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> >> >> >>";
        using TextPage page = new TextPage(Pattern).Raw("/Pattern cs /P scn").Text(50, 100, 20, "text");

        XElement gradient = Shape(page).Descendants(s_a + "gradFill").Single();

        Assert.AreEqual("0", gradient.Element(s_a + "lin")!.Attribute("ang")!.Value);
        XElement[] stops = [.. gradient.Descendants(s_a + "gs")];
        Assert.AreEqual("FF0000 0000FF", stops[0].Descendants(s_a + "srgbClr").Single().Attribute("val")!.Value + " " + stops[^1].Descendants(s_a + "srgbClr").Single().Attribute("val")!.Value);
        Assert.IsFalse(page.Guard.Aggregator!.Counts.ContainsKey("PS3110"));
    }

    [TestMethod]
    [Requirement("FR-IMP-319")]
    public void AnotherPattern_IsItsAverageColor()
    {
        const string Pattern = "/Pattern << /P << /PatternType 2 /Shading << /ShadingType 3 /ColorSpace /DeviceGray /Coords [50 700 0 50 700 90] /Function << /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >> >> >> >>";
        using TextPage page = new TextPage(Pattern).Raw("/Pattern cs /P scn").Text(50, 100, 20, "text");

        string color = Shape(page).Descendants(s_a + "srgbClr").Single().Attribute("val")!.Value;

        Assert.AreEqual(128, Convert.ToInt32(color[..2], 16), 2);
        Assert.AreEqual(1, page.Guard.Aggregator!.Counts["PS3110"]);
    }

    [TestMethod]
    [Requirement("FR-IMP-320")]
    [DataRow("KeepTransparent", "000000 alpha=0")]
    [DataRow("MakeVisible", "000000")]
    [DataRow("Drop", "")]
    public void InvisibleText_FollowsThePolicy(string policy, string expected)
    {
        using TextPage page = new TextPage().Raw("1 0 0 rg 3 Tr").Text(50, 100, 10, "hidden");
        string xml = page.SlideXml(new TextConversionOptions { InvisibleText = Enum.Parse<InvisibleTextPolicy>(policy) });

        XElement? color = Parse(xml).Descendants(s_a + "rPr").Descendants(s_a + "srgbClr").SingleOrDefault();

        Assert.AreEqual(expected, color is null ? string.Empty : color.Attribute("val")!.Value + string.Concat(color.Elements().Select(static element => " " + element.Name.LocalName + "=" + element.Attribute("val")!.Value)));
    }

    [TestMethod]
    [Requirement("SR-IMP-013")]
    public void EveryScript_NamesItsFont()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "\u6F22\u5B57").Text(50, 300, 10, "\u05DD\u05D5\u05DC\u05E9").Text(50, 500, 10, "text");

        string[] fonts = [.. Parse(page.SlideXml()).Descendants(s_a + "rPr").Select(static properties => string.Join(' ', properties.Elements().Skip(1).Select(static font => font.Name.LocalName)))];

        Assert.AreEqual("latin ea|latin cs|latin", string.Join('|', fonts));
    }

    [TestMethod]
    [Requirement("SR-IMP-013")]
    public void TheLanguageAndTheLink_AreWritten()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "see this");
        var link = new PdfLink(new PdfRectangle(0, 0, 1, 1), [], PdfLinkKind.External, "https://example.com/");
        var options = new TextConversionOptions { Language = "fr-FR", CreateLink = static link => Hyperlink.ToUrl(link.Address!) };

        string xml = page.SlideXml(options, [new PlacedLink(link, [new LinkedGlyphs(page.Marks.OfType<TextMark>().Single(), 4, 4)])]);

        XElement[] runs = [.. Parse(xml).Descendants(s_a + "r")];
        Assert.IsTrue(runs.All(static run => run.Element(s_a + "rPr")!.Attribute("lang")!.Value == "fr-FR"));
        Assert.AreEqual("this", runs.Single(static run => run.Descendants(s_a + "hlinkClick").Any()).Value);
    }

    [TestMethod]
    [Requirement("FR-IMP-310")]
    [DataRow("Blocks", "one paragraph.\ntwo lines that are a paragraph together|far away")]
    [DataRow("Paragraphs", "one paragraph.|two lines that are a paragraph together|far away")]
    [DataRow("Lines", "one paragraph.|two lines that are|a paragraph together|far away")]
    public void TheGrouping_SelectsWhatABoxHolds(string grouping, string expected)
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "one paragraph.").Lines(50, 118, 10, 12, "two lines that are", "a paragraph together").Text(50, 300, 10, "far away");

        TextPlan plan = page.Plan(new TextConversionOptions { Grouping = Enum.Parse<TextGrouping>(grouping) });

        Assert.AreEqual(expected, string.Join('|', plan.Items.Select(static item => item.Text)));
    }

    // TR-IMP-007 allows one point for first baselines; the model that places the lines is that of the layout, so far less is lost here.
    [TestMethod]
    [Requirement("FR-IMP-317")]
    [DataRow(10.0, 12.0)]
    [DataRow(24.0, 30.0)]
    [DataRow(18.0, 18.0)]
    public void Baselines_AreWhereThePageHasThem(double size, double pitch)
    {
        using TextPage page = new TextPage { HasFonts = true }.Lines(60, 100, size, pitch, "The first line. ", "Second line!", "Third").Text(60, 120 + (3 * pitch), size, "Another paragraph").Text(400, 400, size, "alone");
        using Presentation presentation = page.Convert(new TextConversionOptions { Grouping = TextGrouping.Blocks });

        // With this grouping the lines of one paragraph can break elsewhere, because the font is another one; the first line of each stays.
        IReadOnlyList<(string Text, double X, double Y)> drawn = TextPage.Draw(presentation);

        AssertAt(drawn, "The", 60, 100);
        AssertAt(drawn, "Second", 60, 100 + pitch);
        AssertAt(drawn, "Another", 60, 120 + (3 * pitch));
        AssertAt(drawn, "alone", 400, 400);
    }

    [TestMethod]
    [Requirement("FR-IMP-317")]
    [DataRow(30.0)]
    [DataRow(90.0)]
    [DataRow(180.0)]
    [DataRow(312.4)]
    public void TurnedText_IsATurnedBox(double angle)
    {
        double radians = angle * Math.PI / 180;
        using TextPage page = new TextPage { HasFonts = true }.Text(400, 300, 20, "turned text", angle: angle)
            .Text(400 - (24 * Math.Sin(radians)), 300 + (24 * Math.Cos(radians)), 20, "second line", angle: angle);
        using Presentation presentation = page.Convert(new TextConversionOptions { Grouping = TextGrouping.Lines });

        Assert.AreEqual(angle, (double)Parse(TextPage.SlideXml(presentation)).Descendants(s_a + "xfrm").Last().Attribute("rot")! / 60000, 0.05);
        IReadOnlyList<(string Text, double X, double Y)> drawn = TextPage.Draw(presentation);
        AssertAt(drawn, "turned", 400, 300);
        AssertAt(drawn, "second", 400 - (24 * Math.Sin(radians)), 300 + (24 * Math.Cos(radians)));
    }

    [TestMethod]
    [Requirement("FR-IMP-225")]
    public void VerticalText_IsAVerticalBox()
    {
        using TextPage page = new TextPage().Text(300, 100, 20, "\u7E26\u66F8\u304D", "V");

        XElement shape = Shape(page);

        Assert.AreEqual("eaVert", shape.Descendants(s_a + "bodyPr").Single().Attribute("vert")!.Value);
        XElement extent = shape.Descendants(s_a + "xfrm").Single().Element(s_a + "ext")!;
        Assert.IsNull(shape.Descendants(s_a + "xfrm").Single().Attribute("rot"));
        Assert.AreEqual(60.4 * Emu, (double)extent.Attribute("cy")!, 1);

        // The column is 20 points wide and centered at 300.
        double left = (double)shape.Descendants(s_a + "off").Single().Attribute("x")! / Emu;
        Assert.AreEqual(300, left + ((double)extent.Attribute("cx")! / Emu / 2), 3);
    }

    [TestMethod]
    [Requirement("FR-IMP-313")]
    public void Shapes_AreInReadingOrder()
    {
        using TextPage page = new TextPage().Text(50, 300, 10, "third").Text(50, 200, 10, "second").Text(50, 100, 10, "first");

        TextPlan plan = page.Plan();

        Assert.AreEqual("first second third", string.Join(' ', plan.Items.Select(static item => item.Text)));
        Assert.IsTrue(plan.Items.Zip(plan.Items.Skip(1)).All(static pair => pair.First.Order <= pair.Second.Order));
    }

    [TestMethod]
    public void TextThatAPictureCovers_StaysBehindIt()
    {
        // The second text is painted first and lies under the rectangle, so it cannot move above it.
        using TextPage page = new TextPage().Text(50, 200, 10, "covered").Fill(40, 180, 100, 40).Text(50, 100, 10, "first");

        TextPlan plan = page.Plan();

        Assert.AreEqual("first covered", string.Join(' ', plan.Items.Select(static item => item.Text)));
        Assert.AreEqual("2 0", string.Join(' ', plan.Items.Select(static item => item.Order)));
    }

    private static void AssertAt(IReadOnlyList<(string Text, double X, double Y)> drawn, string text, double x, double y)
    {
        (string Text, double X, double Y) found = drawn.First(run => run.Text.StartsWith(text, StringComparison.Ordinal));
        Assert.AreEqual(x, found.X, 0.25, text);
        Assert.AreEqual(y, found.Y, 0.25, text);
    }

    // Runs of a single space count.
    private static XDocument Parse(string xml)
    {
        return XDocument.Parse(xml, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }

    private static XElement Shape(TextPage page)
    {
        return Parse(page.SlideXml()).Descendants(s_p + "sp").Single();
    }

    private static string Attributes(XElement element)
    {
        return Spaces().Replace(string.Join(' ', element.Attributes().Select(static attribute => attribute.Name.LocalName + "=" + attribute.Value)), " ");
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
