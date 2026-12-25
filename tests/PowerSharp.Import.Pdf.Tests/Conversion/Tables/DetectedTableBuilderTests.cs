// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Tests.Conversion.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Tables;

[TestClass]
[Requirement("FR-IMP-331")]
[Requirement("SR-IMP-018")]
public sealed class DetectedTableBuilderTests
{
    private const int Point = 12700;

    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    [TestMethod]
    public void ARuledTable_BecomesATable()
    {
        using TextPage page = new TextPage().Text(100, 60, 10, "Before").Grid().Cells(TablePage.Texts).Text(100, 200, 10, "After");

        TextPlan plan = page.Plan(TablePage.Options);
        XElement slide = Slide(page);

        Assert.AreEqual("Before|Name\tFirst\tSecond\nnorth\t12\t7\nsouth\t3\t45|After", string.Join('|', plan.Items.Select(static item => item.Text)));
        Assert.HasCount(8, plan.Consumed);
        XElement frame = slide.Descendants(s_p + "graphicFrame").Single();
        Assert.StartsWith("Table ", (string)frame.Descendants(s_p + "cNvPr").Single().Attribute("name")!);
        Assert.AreEqual("http://schemas.openxmlformats.org/drawingml/2006/table", (string)frame.Descendants(s_a + "graphicData").Single().Attribute("uri")!);
        Assert.AreEqual($"{100 * Point},{100 * Point}", (string)frame.Descendants(s_a + "off").Single().Attribute("x")! + "," + (string)frame.Descendants(s_a + "off").Single().Attribute("y")!);
        Assert.IsEmpty(frame.Descendants(s_a + "tableStyleId"));
        Assert.AreEqual(string.Join(' ', Enumerable.Repeat(100 * Point, 3)), string.Join(' ', frame.Descendants(s_a + "gridCol").Select(static column => (string)column.Attribute("w")!)));
        Assert.AreEqual(string.Join(' ', Enumerable.Repeat(20 * Point, 3)), string.Join(' ', frame.Descendants(s_a + "tr").Select(static row => (string)row.Attribute("h")!)));
        Assert.AreEqual(string.Join('|', TablePage.Texts), string.Join('|', frame.Descendants(s_a + "tc").Select(static cell => string.Concat(cell.Descendants(s_a + "t").Select(static text => text.Value)))));
        Assert.AreEqual(2, slide.Descendants(s_p + "sp").Count());
    }

    [TestMethod]
    public void WithoutTheOption_NothingIsATable()
    {
        using TextPage page = new TextPage().Grid().Cells(TablePage.Texts);

        TextPlan plan = page.Plan();

        Assert.IsEmpty(plan.Consumed);
        Assert.IsFalse(plan.Items.Any(static item => item.Text.Contains('\t', StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Borders_HaveTheWidthColorAndDashOfTheirLines()
    {
        // The line under the first row is red, 2 points wide and dashed in dashes of four widths with gaps of three.
        using TextPage page = new TextPage().Raw("0 0 1 RG").Grid(0.5).Raw("1 0 0 RG [8 6] 0 d").Line(100, 120, 400, 120, 2).Raw("[] 0 d").Cells(TablePage.Texts);

        XElement[] cells = Cells(page);

        foreach (XElement line in (XElement[])[Side(cells[0], "lnB")!, Side(cells[3], "lnT")!])
        {
            Assert.AreEqual(2 * Point, (int)line.Attribute("w")!);
            Assert.AreEqual("FF0000", Color(line));
            Assert.AreEqual("dash", (string)line.Element(s_a + "prstDash")!.Attribute("val")!);
        }

        Assert.AreEqual(Point / 2, (int)Side(cells[0], "lnT")!.Attribute("w")!);
        Assert.AreEqual("0000FF", Color(Side(cells[0], "lnR")!));
    }

    [TestMethod]
    public void ADoubleLine_IsACompoundLine()
    {
        using TextPage page = new TextPage().Grid(0.5).Line(100, 121.5, 400, 121.5, 0.5).Cells("a", "b", "c", "", "", "", "g", "h", "i");

        XElement line = Side(Cells(page)[0], "lnB")!;

        Assert.AreEqual("dbl", (string)line.Attribute("cmpd")!);
        Assert.AreEqual(2 * Point, (int)line.Attribute("w")!);
    }

    [TestMethod]
    public void FilledRectangles_FillTheCellsThatTheyCover()
    {
        // The first row is filled as a whole, one more cell on its own.
        using TextPage page = new TextPage().Raw("1 1 0 rg").Fill(100, 100, 300, 20).Raw("0 1 0 rg").Fill(200.5, 140.5, 99, 19).Raw("0 g").Grid().Cells(TablePage.Texts);

        XElement slide = Slide(page);
        TextPlan plan = page.Plan(TablePage.Options);

        Assert.AreEqual("FFFF00 FFFF00 FFFF00 - - - - 00FF00 -", string.Join(' ', slide.Descendants(s_a + "tcPr").Select(static cell => cell.Element(s_a + "solidFill") is { } fill ? Color(fill) : "-")));
        Assert.AreEqual("1", (string)slide.Descendants(s_a + "tblPr").Single().Attribute("firstRow")!);
        Assert.HasCount(10, plan.Consumed);
    }

    [TestMethod]
    public void ATransparentFill_IsMixedWithTheOneUnderIt()
    {
        using TextPage page = new TextPage("/ExtGState << /H << /ca 0.5 >> /O << /ca 1 >> >>")
            .Raw("1 0 0 rg").Fill(100, 100, 100, 20).Raw("/H gs 0 0 1 rg").Fill(100, 100, 100, 20).Raw("/O gs 0 g").Grid().Cells(TablePage.Texts);

        Assert.AreEqual("800080", Color(Cells(page)[0].Element(s_a + "tcPr")!.Element(s_a + "solidFill")!));
    }

    [TestMethod]
    public void ASmallRectangleInACell_StaysAShape()
    {
        using TextPage page = new TextPage().Raw("0 1 0 rg").Fill(180, 105, 10, 10).Raw("0 g").Grid().Cells(TablePage.Texts);

        TextPlan plan = page.Plan(TablePage.Options);

        Assert.AreEqual(1, plan.Items.Count);
        Assert.IsFalse(plan.Consumed.Contains(page.Marks[0]));

        // The table has no fills, so what is painted before its lines is still seen.
        Assert.IsGreaterThan(0, plan.Items[0].Order);
    }

    [TestMethod]
    public void ContentThatAFillWouldHide_KeepsTheDrawing()
    {
        // The square is painted between the fills of two cells.
        using TextPage page = new TextPage().Raw("1 1 0 rg").Fill(100, 100, 100, 20).Raw("0 1 0 rg").Fill(180, 105, 10, 10).Raw("1 1 0 rg").Fill(200, 100, 100, 20).Raw("0 g")
            .Grid().Cells(TablePage.Texts);

        TextPlan plan = page.Plan(TablePage.Options);

        Assert.IsEmpty(plan.Consumed);
        Assert.AreEqual(string.Concat(TablePage.Texts.Order(StringComparer.Ordinal)), string.Concat(plan.Items.SelectMany(static item => item.Text.Split('\n', ' ')).Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    public void APathWithLinesOutsideOfTheTable_KeepsTheDrawing()
    {
        // One path has the first line of the grid and a line far below it.
        using TextPage page = new TextPage().Grid().Raw("100 700 m 400 700 l 100 300 m 400 300 l S").Cells(TablePage.Texts);

        Assert.IsEmpty(page.Plan(TablePage.Options).Consumed);
    }

    [TestMethod]
    public void MissingLines_AreMergedCells()
    {
        using TextPage page = new TextPage()
            .Line(100, 100, 400, 100).Line(100, 120, 400, 120).Line(100, 140, 300, 140).Line(100, 160, 400, 160)
            .Line(100, 100, 100, 160).Line(200, 120, 200, 160).Line(300, 100, 300, 160).Line(400, 100, 400, 160)
            .Cells("wide", "", "c", "d", "e", "", "g", "h", "").Text(305, 143, 10, "tall");

        XElement[] cells = Cells(page);

        Assert.AreEqual("2", (string)cells[0].Attribute("gridSpan")!);
        Assert.AreEqual("1", (string)cells[1].Attribute("hMerge")!);
        Assert.AreEqual("2", (string)cells[5].Attribute("rowSpan")!);
        Assert.AreEqual("1", (string)cells[8].Attribute("vMerge")!);
        Assert.AreEqual("tall", string.Concat(cells[5].Descendants(s_a + "t").Select(static text => text.Value)));
        Assert.AreEqual("ctr", (string)cells[5].Element(s_a + "tcPr")!.Attribute("anchor")!);
        Assert.IsNotNull(Side(cells[0], "lnR"));
        Assert.IsNull(Side(cells[1], "lnL"));
    }

    [TestMethod]
    [DataRow(5.0, 13.0, 5.0, "t", DisplayName = "At the top")]
    [DataRow(5.0, 53.0, 5.0, "b", DisplayName = "At the bottom")]
    [DataRow(5.0, 33.0, 5.0, "ctr", DisplayName = "In the middle")]
    public void Margins_ComeFromTheText(double x, double y, double left, string anchor)
    {
        // Rows of 60 points.
        using var page = new TextPage();
        for (int i = 0; i < 3; i++)
        {
            _ = page.Line(100, 100 + (60 * i), 300, 100 + (60 * i)).Line(100 + (100 * i), 100, 100 + (100 * i), 220);
        }

        for (int i = 0; i < 4; i++)
        {
            _ = page.Text(100 + (100 * (i % 2)) + x, 100 + (60 * (i / 2)) + y, 10, "abcde"[..(5 - i)]);
        }

        XElement format = Cells(page)[0].Element(s_a + "tcPr")!;

        Assert.AreEqual(anchor, (string?)format.Attribute("anchor") ?? "t");
        Assert.AreEqual(left * Point, (double)format.Attribute("marL")!, 1);
    }

    [TestMethod]
    [DataRow("r", 95.0, DisplayName = "Right")]
    [DataRow("ctr", 50.0, DisplayName = "Center")]
    public void AColumn_ShowsTheAlignmentOfItsTexts(string alignment, double place)
    {
        string[] texts = ["one", "three", "seventy", "a", "eleven", "to", "four", "x", "eighteen"];
        using TextPage page = new TextPage().Grid();
        for (int i = 0; i < 9; i++)
        {
            double width = 5 * texts[i].Length;
            _ = page.Text(100 + (100 * (i % 3)) + place - (alignment == "r" ? width : width / 2), 113 + (20 * (i / 3)), 10, texts[i]);
        }

        Assert.IsTrue(Cells(page).All(cell => (string?)cell.Descendants(s_a + "pPr").Single().Attribute("algn") == alignment));
    }

    [TestMethod]
    public void LowEmptyRows_KeepTheirHeight()
    {
        using TextPage page = new TextPage().Grid().Cells("a", "b", "c", "d", "e", "f");

        XElement empty = Cells(page)[8];

        // A row of 20 points has no room for the default size of 18 points with its margins.
        Assert.AreEqual(1600, (int)empty.Descendants(s_a + "endParaRPr").Single().Attribute("sz")!);
        Assert.AreEqual(0, (int)empty.Element(s_a + "tcPr")!.Attribute("marT")!);
    }

    [TestMethod]
    public void DrawnTables_HaveTheirTextWhereThePageHasIt()
    {
        using TextPage page = new TextPage { HasFonts = true }.Grid().Cells(TablePage.Texts);
        using Presentation presentation = page.Convert(TablePage.Options);

        IReadOnlyList<(string Text, double X, double Y)> drawn = TextPage.Draw(presentation);

        for (int i = 0; i < 9; i++)
        {
            (string _, double x, double y) = drawn.Single(run => run.Text == TablePage.Texts[i]);
            Assert.AreEqual(113 + (20 * (i / 3)), y, 0.1);
            Assert.AreEqual(105 + (100 * (i % 3)), x, 0.1);
        }
    }

    [TestMethod]
    [Timeout(10_000)]
    public void AThousandLinesThatCross_AreRefusedQuickly()
    {
        using var page = new TextPage();
        for (int i = 0; i < 1000; i++)
        {
            _ = page.Line(100, 100 + (0.5 * i), 700, 100 + (0.5 * i), 0.1).Line(100 + (0.5 * i), 100, 100 + (0.5 * i), 700, 0.1);
        }

        Assert.AreEqual("text", string.Join('|', page.Text(100, 90, 10, "text").Plan(TablePage.Options).Items.Select(static item => item.Text)));
    }

    private static XElement Slide(TextPage page)
    {
        return XDocument.Parse(page.SlideXml(TablePage.Options)).Root!;
    }

    private static XElement[] Cells(TextPage page)
    {
        return [.. Slide(page).Descendants(s_a + "tc")];
    }

    private static XElement? Side(XElement cell, string name)
    {
        return cell.Element(s_a + "tcPr")!.Element(s_a + name);
    }

    private static string Color(XElement element)
    {
        return (string)element.DescendantsAndSelf(s_a + "srgbClr").Single().Attribute("val")!;
    }
}
