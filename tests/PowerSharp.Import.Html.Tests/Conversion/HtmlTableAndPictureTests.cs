// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Conversion;

/// <summary>Tests of tables and pictures on slides (T31.25.08, FR-IMP-385, FR-IMP-386, SR-IMP-081, SR-IMP-082).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HtmlTableAndPictureTests
{
    private static readonly string[] s_cellAttributes = ["anchor", "marL", "marR", "marT", "marB"];
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly HtmlSlideImportOptions s_pictures = new() { Content = new HtmlImportOptions { Images = HtmlImagePolicy.Pictures } };

    private static HtmlSlidesImportResult Import(Presentation presentation, string html, HtmlSlideImportOptions? options = null)
    {
        return HtmlImporter.ImportSlides(presentation, html, options);
    }

    // The XML of the last slide after saving.
    private static XElement Save(Presentation presentation)
    {
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        using var package = new ZipArchive(file, ZipArchiveMode.Read);
        ZipArchiveEntry entry = package.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal)).OrderBy(static entry => entry.FullName.Length).ThenBy(static entry => entry.FullName, StringComparer.Ordinal).Last();
        using Stream stream = entry.Open();
        return XElement.Load(stream);
    }

    private static XElement SaveTable(string html, HtmlSlideImportOptions? options = null)
    {
        using var presentation = Presentation.Create();
        _ = Import(presentation, html, options);
        return Save(presentation).Descendants(s_a + "tbl").Single();
    }

    // Each cell as text and what its spans say, rows separated by |.
    private static string Grid(XElement table)
    {
        return string.Join(" | ", table.Elements(s_a + "tr").Select(static row => string.Join(' ', row.Elements(s_a + "tc").Select(static cell =>
            string.Concat(cell.Descendants(s_a + "t").Select(static text => text.Value)) + string.Concat(cell.Attributes().Select(static attribute => "[" + attribute.Name + "=" + attribute.Value + "]"))))));
    }

    [TestMethod]
    [DataRow("<table><tr><td>a<td>b<tr><td>c<td>d</table>", "a b | c d")]
    [DataRow("<table><tr><td colspan=2>a<tr><td>c<td>d</table>", "a[gridSpan=2] [hMerge=1] | c d")]
    [DataRow("<table><tr><td rowspan=2>a<td>b<tr><td>d</table>", "a[rowSpan=2] b | [vMerge=1] d")]
    [DataRow("<table><tr><td>a<td>b<tr><td colspan=1000>c</table>", "a b | c[gridSpan=2] [hMerge=1]", DisplayName = "columns without a cell of their own do not exist")]
    [DataRow("<table><tr><td rowspan=65534>a<td>b<tr><td>c</table>", "a[rowSpan=2] b | [vMerge=1] c")]
    [DataRow("<table><tbody><tr><td rowspan=0>a<td>b<tr><td>c</tbody><tbody><tr><td>d<td>e</table>", "a[rowSpan=2] b | [vMerge=1] c | d e", DisplayName = "a span ends with its group")]
    [DataRow("<table><tr><td>a<tr><td>b<td>c</table>", "a  | b c", DisplayName = "a short row")]
    [DataRow("<table><tr><td>a<td rowspan=2>b<tr><td colspan=2>c</table>", "a b[rowSpan=2] | c [vMerge=1]", DisplayName = "cells that would overlap")]
    [Requirement("FR-IMP-385")]
    [Requirement("SR-IMP-081")]
    public void Spans_BecomeMerges(string html, string expected)
    {
        Assert.AreEqual(expected, Grid(SaveTable(html)));
    }

    [TestMethod]
    [Requirement("FR-IMP-385")]
    [Requirement("SR-IMP-081")]
    public void HeaderRows_AreMarked()
    {
        XElement table = SaveTable("<table><tr><th>a<th>b<tr><td>c<td>d</table>");
        Assert.AreEqual("1", (string?)table.Element(s_a + "tblPr")!.Attribute("firstRow"));
        Assert.AreEqual("1 1 - -", string.Join(' ', table.Descendants(s_a + "r").Select(static run => (string?)run.Element(s_a + "rPr")?.Attribute("b") ?? "-")));
        table = SaveTable("<table><tr><th>a<td>b<tr><td>c<td>d</table>");
        Assert.AreNotEqual("1", (string?)table.Element(s_a + "tblPr")!.Attribute("firstRow"));
    }

    [TestMethod]
    [Requirement("SR-IMP-081")]
    public void CellStyles_AreWritten()
    {
        XElement table = SaveTable("<table><tr><td style=\"background-color:#ff0000;border:1px solid #00ff00;vertical-align:middle;padding:2pt 4pt;text-align:center\">a</table>");
        XElement cell = table.Descendants(s_a + "tcPr").Single();
        Assert.AreEqual("FF0000", (string?)cell.Element(s_a + "solidFill")!.Element(s_a + "srgbClr")!.Attribute("val"));
        Assert.AreEqual("ctr 50800 50800 25400 25400", string.Join(' ', s_cellAttributes.Select(name => (string?)cell.Attribute(name))));
        foreach (string side in new[] { "lnL", "lnR", "lnT", "lnB" })
        {
            XElement line = cell.Element(s_a + side)!;
            Assert.AreEqual("9525", (string?)line.Attribute("w"));
            Assert.AreEqual("00FF00", (string?)line.Element(s_a + "solidFill")!.Element(s_a + "srgbClr")!.Attribute("val"));
        }

        Assert.AreEqual("ctr", (string?)table.Descendants(s_a + "pPr").Single().Attribute("algn"));
    }

    [TestMethod]
    [DataRow("solid", "solid", "sng")]
    [DataRow("dashed", "dash", "sng")]
    [DataRow("dotted", "sysDot", "sng")]
    [DataRow("double", "solid", "dbl")]
    [Requirement("SR-IMP-081")]
    public void BorderStyles_AreWritten(string style, string dash, string compound)
    {
        XElement line = SaveTable("<table><tr><td style=\"border:3px " + style + " red\">a</table>").Descendants(s_a + "lnL").Single();
        Assert.AreEqual(dash, (string?)line.Element(s_a + "prstDash")?.Attribute("val") ?? "solid");
        Assert.AreEqual(compound, (string?)line.Attribute("cmpd") ?? "sng");
    }

    [TestMethod]
    [DataRow("border-right:3px solid red", "border-left:1px solid blue", "28575 FF0000", DisplayName = "the wider one")]
    [DataRow("border-right:1px dashed red", "border-left:1px solid blue", "9525 0000FF", DisplayName = "the stronger style")]
    [DataRow("border-right:1px solid red", "border-left:1px solid blue", "9525 FF0000", DisplayName = "the left one")]
    [DataRow("border-right:3px solid red", "border-left:hidden", "none", DisplayName = "hidden")]
    [Requirement("SR-IMP-081")]
    public void SharedBorders_AreResolved(string left, string right, string expected)
    {
        XElement table = SaveTable("<table><tr><td style=\"" + left + "\">a<td style=\"" + right + "\">b</table>");
        XElement[] cells = [.. table.Descendants(s_a + "tcPr")];
        foreach (XElement line in new[] { cells[0].Element(s_a + "lnR")!, cells[1].Element(s_a + "lnL")! })
        {
            Assert.AreEqual(expected, line.Element(s_a + "noFill") is not null ? "none" : (string?)line.Attribute("w") + " " + (string?)line.Element(s_a + "solidFill")!.Element(s_a + "srgbClr")!.Attribute("val"));
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-385")]
    public void ColumnWidths_FollowTheDocument()
    {
        XElement table = SaveTable("<table><tr><td style=\"width:25%\">a<td>b</table>");
        long[] widths = [.. table.Element(s_a + "tblGrid")!.Elements().Select(static column => (long)column.Attribute("w")!)];
        Assert.AreEqual(0.25, widths[0] / (double)widths.Sum(), 0.001);
        table = SaveTable("<table width=200><colgroup><col width=50><col></colgroup><tr><td>a<td>b</table>");
        widths = [.. table.Element(s_a + "tblGrid")!.Elements().Select(static column => (long)column.Attribute("w")!)];
        Assert.AreEqual(150.0, Length.FromPoints(1).Emu is var point ? widths.Sum() / (double)point : 0, 0.1);
        Assert.AreEqual(0.25, widths[0] / (double)widths.Sum(), 0.001);
    }

    [TestMethod]
    [Requirement("FR-IMP-385")]
    public void ATable_StandsBelowTheTextAndItsCaptionAboveIt()
    {
        using var presentation = Presentation.Create();
        Slide slide = Import(presentation, "<h1>T</h1><p>a<table><caption>c</caption><tr><td>b</table>").Slides.Single();
        AutoShape body = SlidePage.FindBody(slide)!;
        Table table = slide.Shapes.Shapes.OfType<Table>().Single();
        AutoShape caption = slide.Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.IsTextBox);
        Assert.AreEqual("c", HtmlDeck.Texts(caption.TextBody!.Paragraphs));
        Assert.IsLessThanOrEqualTo(Top(caption), Bottom(body));
        Assert.IsLessThanOrEqualTo(Top(table), Bottom(caption));
        Assert.AreEqual(Left(body), Left(table));
    }

    [TestMethod]
    [Requirement("FR-IMP-385")]
    public void WhatDoesNotFit_GoesToTheNextSlide()
    {
        using var presentation = Presentation.Create();
        string rows = string.Concat(Enumerable.Repeat("<tr><td>a<td>b", 8));
        HtmlSlidesImportResult result = Import(presentation, "<h1>T</h1><p>a<p>b<p>c<p>d<table>" + rows + "</table><p>e");
        Assert.HasCount(3, result.Slides);
        Assert.AreEqual("0 1 0", string.Join(' ', result.Report.Units.Select(static unit => unit.Tables)));
        Assert.IsTrue(result.Slides.Skip(1).All(static slide => HtmlDeck.Text(slide.Shapes.Shapes.OfType<AutoShape>().First().TextBody!.Paragraphs[0]) == "T (cont.)"));
        Assert.IsNull(SlidePage.FindBody(result.Slides[1]), "The empty placeholder is gone.");
        Assert.AreEqual("e", HtmlDeck.Texts(SlidePage.FindBody(result.Slides[2])!.TextBody!.Paragraphs));
    }

    [TestMethod]
    [Requirement("FR-IMP-385")]
    public void WithoutShapes_RowsAreParagraphs()
    {
        using var presentation = Presentation.Create();
        Slide slide = Import(presentation, "<table><tr><td>a<td>b</table>", new HtmlSlideImportOptions { TablesAsShapes = false }).Slides.Single();
        Assert.IsEmpty(slide.Shapes.Shapes.OfType<Table>());
        Assert.AreEqual("a\tb", HtmlDeck.Texts(SlidePage.FindBody(slide)!.TextBody!.Paragraphs));
    }

    [TestMethod]
    [Requirement("FR-IMP-385")]
    [Requirement("TR-IMP-016")]
    public void AHugeTable_IsReadAsText()
    {
        using var deck = new HtmlDeck();
        string html = "<table>" + string.Concat(Enumerable.Repeat("<tr><td>a<td>b", 10_001)) + "</table>";
        HtmlSlidesImportResult result = Import(deck.Presentation, html, new HtmlSlideImportOptions { Overflow = HtmlOverflow.None, Content = new HtmlImportOptions { Limits = new HtmlImportLimits { MaxParagraphs = 20_000 }, Diagnostics = new DiagnosticsOptions { Sink = deck.Sink } } });
        Assert.HasCount(10_001, SlidePage.FindBody(result.Slides.Single())!.TextBody!.Paragraphs);
        Assert.AreEqual("PS3130(table)", HtmlDeck.Codes(deck.Sink));

        // Cells that claim many rows and columns make no large grid, and too many of them make none.
        const string Hostile = "<td colspan=1000 rowspan=65534>a";
        result = Import(deck.Presentation, "<table><tr>" + string.Concat(Enumerable.Repeat(Hostile, 5)) + "<tr>" + string.Concat(Enumerable.Repeat(Hostile, 5)) + "</table>");
        Table table = result.Slides[0].Shapes.Shapes.OfType<Table>().Single();
        Assert.AreEqual("2 10", table.Rows.Count + " " + table.Columns.Count);
        result = Import(deck.Presentation, "<table>" + string.Concat(Enumerable.Repeat("<tr>" + string.Concat(Enumerable.Repeat(Hostile, 20)), 50)) + "</table>");
        Assert.IsFalse(result.Slides.Any(static slide => slide.Shapes.Shapes.OfType<Table>().Any()));
    }

    [TestMethod]
    [Requirement("FR-IMP-386")]
    [Requirement("SR-IMP-082")]
    public void AnImage_IsAPicture()
    {
        using var presentation = Presentation.Create();
        Slide slide = Import(presentation, "<p>a<a href=\"https://example.org/\"><img alt=\"A dot\" width=40 height=20 src=\"" + HtmlDeck.Pixel + "\"></a>", s_pictures).Slides.Single();
        PictureFrame picture = slide.Shapes.Shapes.OfType<PictureFrame>().Single();
        Assert.AreEqual("A dot", picture.AltText);
        Assert.IsFalse(picture.IsDecorative);
        Assert.AreEqual("https://example.org/", picture.ClickAction!.Url);
        Assert.AreEqual((30.0, 15.0), Size(picture));
        Assert.IsLessThanOrEqualTo(Top(picture), Bottom(SlidePage.FindBody(slide)!));
        XElement saved = Save(presentation);
        Assert.AreEqual("A dot", (string?)saved.Descendants(s_p + "pic").Single().Descendants(s_p + "cNvPr").Single().Attribute("descr"));
    }

    [TestMethod]
    [Requirement("SR-IMP-082")]
    public void AnEmptyAlternativeText_IsDecorative()
    {
        using var presentation = Presentation.Create();
        Assert.IsTrue(Import(presentation, "<img alt=\"\" src=\"" + HtmlDeck.Pixel + "\">", s_pictures).Slides.Single().Shapes.Shapes.OfType<PictureFrame>().Single().IsDecorative);
        Assert.Contains("decorative", Save(presentation).ToString());
    }

    [TestMethod]
    [DataRow("", 0.75, 0.75, DisplayName = "the intrinsic size")]
    [DataRow("width=40", 30, 30, DisplayName = "the proportions")]
    [DataRow("height=40", 30, 30)]
    [DataRow("width=40 style=\"width:10pt;height:20pt\"", 10, 20, DisplayName = "CSS wins")]
    [Requirement("FR-IMP-386")]
    public void Sizes_ComeFromTheDocument(string attributes, double width, double height)
    {
        using var presentation = Presentation.Create();
        PictureFrame picture = Import(presentation, "<img " + attributes + " src=\"" + HtmlDeck.Pixel + "\">", s_pictures).Slides.Single().Shapes.Shapes.OfType<PictureFrame>().Single();
        (double foundWidth, double foundHeight) = Size(picture);
        Assert.AreEqual(Math.Max(1, width), foundWidth, 0.01);
        Assert.AreEqual(Math.Max(1, height), foundHeight, 0.01);
    }

    [TestMethod]
    [Requirement("FR-IMP-386")]
    public void ALargeFigure_FitsWithItsCaption()
    {
        using var presentation = Presentation.Create();
        Slide slide = Import(presentation, "<h1>T</h1><figure><img alt=x width=9000 height=9000 src=\"" + HtmlDeck.Pixel + "\"><figcaption>c</figcaption></figure>", s_pictures).Slides.Single();
        PictureFrame picture = slide.Shapes.Shapes.OfType<PictureFrame>().Single();
        AutoShape caption = slide.Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.IsTextBox);
        Assert.AreEqual("c", HtmlDeck.Texts(caption.TextBody!.Paragraphs));
        Assert.IsLessThanOrEqualTo(Top(caption), Bottom(picture));
        Assert.IsLessThanOrEqualTo(presentation.SlideSize.Height.ToPoints(), Bottom(caption));
        (double width, double height) = Size(picture);
        Assert.AreEqual(width, height, 0.01);
    }

    [TestMethod]
    [Requirement("FR-IMP-386")]
    public void AFigureWithoutAPicture_KeepsItsText()
    {
        using var presentation = Presentation.Create();
        Slide slide = Import(presentation, "<figure><img alt=x src=\"https://example.org/a.png\"><figcaption>c</figcaption></figure>", s_pictures).Slides.Single();
        Assert.AreEqual("x|c", HtmlDeck.Texts(SlidePage.FindBody(slide)!.TextBody!.Paragraphs));
    }

    [TestMethod]
    [Requirement("FR-IMP-002")]
    public void TheSameDocument_GivesTheSameFile()
    {
        const string Html = "<h1>T</h1><p>a <b>b</b><table><tr><th>x<th>y<tr><td>1<td>2</table><img alt=x src=\"" + HtmlDeck.Pixel + "\"><ol><li>c</ol>";
        Assert.AreEqual(Slide(), Slide());

        static string Slide()
        {
            using var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11) });
            _ = Import(presentation, Html, s_pictures);
            return Save(presentation).ToString();
        }
    }

    private static double Top(Shape shape)
    {
        return Math.Round(shape.GetSlideBounds(BoundsKind.Frame).Y.ToPoints(), 2);
    }

    private static double Left(Shape shape)
    {
        return Math.Round(shape.GetSlideBounds(BoundsKind.Frame).X.ToPoints(), 2);
    }

    private static double Bottom(Shape shape)
    {
        PowerSharp.Primitives.Geometry.Rect2D bounds = shape.GetSlideBounds(BoundsKind.Frame);
        return Math.Round((bounds.Y + bounds.Height).ToPoints(), 2);
    }

    private static (double Width, double Height) Size(Shape shape)
    {
        PowerSharp.Primitives.Geometry.Rect2D bounds = shape.GetSlideBounds(BoundsKind.Frame);
        return (Math.Round(bounds.Width.ToPoints(), 2), Math.Round(bounds.Height.ToPoints(), 2));
    }
}
