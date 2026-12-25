// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.NumberFormats;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>
/// Tests of number formats in the cells of a workbook (T31.26.06, FR-IMP-430 to FR-IMP-433, FR-IMP-436): every pair of the conformance suite, and the way from the styles of a
/// file to the text of a cell.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NumberFormatTests
{
    [TestMethod]
    [Requirement("FR-IMP-430")]
    public void Suite_ShowsTheExpectedTexts()
    {
        IReadOnlyList<FormatPair> pairs = [.. FormatPairs.LoadAll().Where(static pair => pair.Culture == "Invariant")];
        List<string> failures = PairFormatting.Run(pairs, []);

        Assert.IsEmpty(failures, string.Join('\n', failures));
        Assert.IsGreaterThanOrEqualTo(500, pairs.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-430")]
    public void Cells_ShowThePairsOfTheSuiteAsTheFormatterDoes()
    {
        FormatPair[] pairs = [.. FormatPairs.LoadAll().Where(static pair => pair.Category == "cells" && pair.Value.Kind == FormatPairValueKind.Number)];
        string formats = string.Concat(pairs.Select(static (pair, i) => $"<numFmt numFmtId=\"{i + 164}\" formatCode=\"{System.Security.SecurityElement.Escape(pair.Code)}\"/>"));
        string styles = "<xf/>" + string.Concat(pairs.Select(static (_, i) => $"<xf numFmtId=\"{i + 164}\"/>"));
        string rows = string.Concat(pairs.Select(static (pair, i) => string.Create(
            System.Globalization.CultureInfo.InvariantCulture, $"<row r=\"{i + 1}\"><c r=\"A{i + 1}\" s=\"{i + 1}\"><v>{pair.Value.Number:R}</v></c></row>")));
        using Workbook workbook = SheetPackages.Open(
            "<sheetData>" + rows + "</sheetData>", null, null, null, SheetPackages.Styles("<numFmts>" + formats + "</numFmts><cellXfs>" + styles + "</cellXfs>"));

        CollectionAssert.AreEqual(pairs.Select(static pair => pair.Expected).ToArray(), workbook.GetRange("A:A").Cells.Select(static cell => cell.FormattedText).ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMP-430")]
    public void BuiltInFormats_NeedNoCodeInTheFile()
    {
        using Workbook workbook = SheetPackages.Open(
            "<sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>0.256</v></c><c r=\"B1\" s=\"2\"><v>45351</v></c><c r=\"C1\" s=\"3\"><v>-3</v></c><c r=\"D1\" s=\"4\"><v>5</v></c></row></sheetData>",
            null, null, null, SheetPackages.Styles("<cellXfs><xf/><xf numFmtId=\"9\"/><xf numFmtId=\"14\"/><xf numFmtId=\"37\"/><xf numFmtId=\"999\"/></cellXfs>"));

        Assert.AreEqual("26%|2/29/2024|(3)|5", string.Join('|', workbook.GetRange("A1:D1").Cells.Select(static cell => cell.FormattedText.Trim())));
    }
}
