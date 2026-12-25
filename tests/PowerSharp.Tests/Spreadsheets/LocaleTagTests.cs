// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of locale tags and of tokens that are approximated in the cells of a workbook (T31.26.07, FR-IMP-434, FR-IMP-435).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LocaleTagTests
{
    [TestMethod]
    [Requirement("FR-IMP-434")]
    [DataRow("#,##0.00 [$€-407]", 1234.5, "1,234.50 €")]
    [DataRow("[$€-407] #,##0", 1234d, "€ 1,234")]
    [DataRow("[$-407]mmmm", 45_351d, "Februar")]
    [DataRow("[$-40C]dddd", 45_351d, "jeudi")]
    [DataRow("[$-F800]dddd, mmmm dd, yyyy", 45_351d, "Thursday, February 29, 2024")]
    [DataRow("[$-F400]h:mm:ss AM/PM", 0.75, "6:00:00 PM")]
    [DataRow("B1yyyy", 45_351d, "2024")]
    public void Tags_ApplyWithoutAReport(string code, double value, string expected)
    {
        Assert.AreEqual((expected, string.Empty), Format(code, value));
    }

    [TestMethod]
    [Requirement("FR-IMP-435")]
    [DataRow("[DBNum1]0", 12d, "12")]
    [DataRow("[DBNum1][$-804]0", 12d, "12")]
    [DataRow("e", 45_351d, "2024")]
    [DataRow("B2yyyy", 45_351d, "2024")]
    [DataRow("[$-2000401]0", 3d, "3")]
    public void UnsupportedTokens_AreReportedAndShowTheClosestText(string code, double value, string expected)
    {
        Assert.AreEqual((expected, "PS3151"), Format(code, value));
    }

    [TestMethod]
    [Requirement("FR-IMP-435")]
    public void Era_IsReported()
    {
        Assert.AreEqual("PS3151", Format("ggge", 45_351).Codes);
    }

    private static (string Text, string Codes) Format(string code, double value)
    {
        WorkbookOpenOptions options = SheetPackages.Collect(out CollectingDiagnosticsSink sink);
        string escaped = System.Security.SecurityElement.Escape(code);
        using Workbook workbook = SheetPackages.Open(
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"<sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>{value}</v></c></row></sheetData>"),
            options, null, null, SheetPackages.Styles("<numFmts><numFmt numFmtId=\"164\" formatCode=\"" + escaped + "\"/></numFmts><cellXfs><xf/><xf numFmtId=\"164\"/></cellXfs>"));
        string text = workbook.GetCell("A1").FormattedText;
        return (text, SheetPackages.Codes(sink));
    }
}
