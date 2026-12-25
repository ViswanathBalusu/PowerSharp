// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of the values of cells (T31.26.03, FR-IMP-414 to FR-IMP-416, FR-IMP-420).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CellValueTests
{
    [TestMethod]
    [Requirement("FR-IMP-414")]
    public void Values_HaveTheTypeOfTheCell()
    {
        using Workbook workbook = SheetPackages.Open(
            "<sheetData><row r=\"1\"><c r=\"A1\"><v>1.5</v></c><c r=\"B1\" t=\"n\"><v>-2E3</v></c><c r=\"C1\" t=\"s\"><v>1</v></c><c r=\"D1\" t=\"str\"><f>\"x\"&amp;1</f><v>x1</v></c>"
            + "<c r=\"E1\" t=\"inlineStr\"><is><t xml:space=\"preserve\"> in </t></is></c><c r=\"F1\" t=\"b\"><v>1</v></c><c r=\"G1\" t=\"b\"><v>0</v></c>"
            + "<c r=\"H1\" t=\"d\"><v>2024-02-29T12:00:00</v></c><c r=\"I1\" s=\"0\"/></row></sheetData>",
            null, null, null, SheetPackages.Strings("<si><t>zero</t></si><si><t>one</t></si>"));

        CollectionAssert.AreEqual(
            new[]
            {
                CellValue.FromNumber(1.5), CellValue.FromNumber(-2000), CellValue.FromText("one"), CellValue.FromText("x1"), CellValue.FromText(" in "),
                CellValue.FromBoolean(true), CellValue.FromBoolean(false), CellValue.FromNumber(45_351.5), CellValue.Empty, CellValue.Empty,
            },
            workbook.GetRange("A1:J1").Cells.Select(static cell => cell.Value).ToArray());
        Assert.AreEqual("1.5|-2000|one|x1| in |TRUE|FALSE|45351.5||", string.Join('|', workbook.GetRange("A1:J1").Cells.Select(static cell => cell.FormattedText)));
    }

    [TestMethod]
    [Requirement("FR-IMP-414")]
    [DataRow("#NULL!")]
    [DataRow("#DIV/0!")]
    [DataRow("#VALUE!")]
    [DataRow("#REF!")]
    [DataRow("#NAME?")]
    [DataRow("#NUM!")]
    [DataRow("#N/A")]
    [DataRow("#GETTING_DATA")]
    [DataRow("#SPILL!")]
    [DataRow("#CALC!")]
    [DataRow("#FIELD!")]
    [DataRow("#BLOCKED!")]
    public void Errors_KeepTheirLiteral(string literal)
    {
        using Workbook workbook = SheetPackages.Open("<sheetData><row r=\"1\"><c r=\"A1\" t=\"e\"><v>" + literal + "</v></c></row></sheetData>");
        WorkbookCell cell = workbook.GetCell("A1");

        Assert.AreEqual(CellValueKind.Error, cell.Value.Kind);
        Assert.AreEqual(literal, cell.FormattedText);
    }

    [TestMethod]
    [Requirement("FR-IMP-415")]
    public void Formulas_AreShownWithTheirCachedValue()
    {
        WorkbookOpenOptions options = SheetPackages.Collect(out CollectingDiagnosticsSink sink);
        using Workbook workbook = SheetPackages.Open(
            "<sheetData><row r=\"1\"><c r=\"A1\"><v>2</v></c><c r=\"B1\"><f t=\"shared\" ref=\"B1:C2\" si=\"0\">A1*$A$1+_xlfn.IFNA(2,1)</f><v>99</v></c>"
            + "<c r=\"C1\"><f t=\"shared\" si=\"0\"/><v>98</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\"><v>5</v></c><c r=\"B2\"><f t=\"shared\" si=\"0\"/><v>97</v></c><c r=\"C2\"><f t=\"shared\" si=\"0\"/></c></row></sheetData>",
            options);

        // The cached 99 is not what the formula gives, so it is seen that the cached value counts.
        Assert.AreEqual(("A1*$A$1+IFNA(2,1)", 99d), Pair(workbook.GetCell("B1")));
        Assert.AreEqual(("B1*$A$1+IFNA(2,1)", 98d), Pair(workbook.GetCell("C1")));
        Assert.AreEqual(("A2*$A$1+IFNA(2,1)", 97d), Pair(workbook.GetCell("B2")));

        // Without a cached value the formula is calculated: B2 is 5 * 2 + 2 when it is calculated and 97 in the file.
        WorkbookCell calculated = workbook.GetCell("C2");
        Assert.AreEqual("B2*$A$1+IFNA(2,1)", calculated.Formula);
        Assert.IsTrue(calculated.Value.Number is 26 or 196, calculated.FormattedText);
        Assert.IsNull(workbook.GetCell("A1").Formula);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-IMP-415")]
    public void Formulas_WithoutCachedValue_AreReportedWhenTheyAreNotCalculated()
    {
        const string Sheet = "<sheetData><row r=\"1\"><c r=\"A1\"><f>1+1</f></c><c r=\"B1\"><f>NOTHING(1)</f></c></row></sheetData>";
        WorkbookOpenOptions options = SheetPackages.Collect(out CollectingDiagnosticsSink sink);
        using Workbook workbook = SheetPackages.Open(Sheet, options with { RecalculateMissing = false });

        Assert.IsTrue(workbook.GetCell("A1").Value.IsEmpty);
        Assert.AreEqual("1+1", workbook.GetCell("A1").Formula);
        Assert.AreEqual("PS3150", SheetPackages.Codes(sink));

        using Workbook calculated = SheetPackages.Open(Sheet);
        Assert.AreEqual(2, calculated.GetCell("A1").Value.Number);
    }

    [TestMethod]
    [Requirement("FR-IMP-416")]
    public void RichStrings_KeepTheirRunsAndNotThePhonetics()
    {
        const string Runs = "<r><t xml:space=\"preserve\">Net </t></r><r><rPr><b/><i/><u val=\"double\"/><strike/><sz val=\"14\"/><color rgb=\"FF112233\"/><rFont val=\"Test\"/>"
            + "<vertAlign val=\"superscript\"/><scheme val=\"minor\"/></rPr><t>sales</t></r><rPh sb=\"0\" eb=\"1\"><t>phonetic</t></rPh>";
        using Workbook workbook = SheetPackages.Open(
            "<sheetData><row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"inlineStr\"><is>" + Runs + "</is></c></row></sheetData>",
            null, null, null, SheetPackages.Strings("<si>" + Runs + "</si>"));

        Assert.AreEqual("Net sales", workbook.GetCell("A1").FormattedText);
        Assert.AreEqual("Net sales", workbook.GetCell("B1").FormattedText);
        WorkbookPackageSource source = workbook.Book.Source!;
        foreach (SharedStringEntry entry in new[] { source.SharedStrings.Entries[0], workbook.Worksheets[0].Cells!.Layout!.FindInlineString(0, 1)! })
        {
            Assert.HasCount(2, entry.Runs!);
            CellFont font = CellStyleTable.ReadRunFont(entry.Runs![1].PropertiesXml!, source);
            Assert.AreEqual(
                new CellFont
                {
                    Name = "Test",
                    Size = 14,
                    Bold = true,
                    Italic = true,
                    Strikethrough = true,
                    Underline = CellUnderline.Double,
                    Script = CellScript.Superscript,
                    Scheme = CellFontScheme.Minor,
                    Color = new WorkbookColor(WorkbookColorKind.Rgb, new(0x11, 0x22, 0x33), 0, 0),
                },
                font);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-420")]
    public void MergedRanges_AreListedAndTheirFirstCellHasTheValue()
    {
        using Workbook workbook = SheetPackages.Open(
            "<sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"/></row></sheetData><mergeCells count=\"2\"><mergeCell ref=\"A1:B2\"/><mergeCell ref=\"D1:D3\"/></mergeCells>");

        string[] expected = ["A1:B2", "D1:D3"];
        CollectionAssert.AreEqual(expected, workbook.Worksheets[0].MergedRanges.Select(static r =>
            new CellAddress(r.Start.Row, r.Start.Column) + ":" + new CellAddress(r.End.Row, r.End.Column)).ToArray());
        Assert.AreEqual("1|", string.Join('|', workbook.GetRange("A1:B1").Cells.Select(static c => c.FormattedText)));
    }

    private static (string? Formula, double Value) Pair(WorkbookCell cell)
    {
        return (cell.Formula, cell.Value.Number);
    }
}
