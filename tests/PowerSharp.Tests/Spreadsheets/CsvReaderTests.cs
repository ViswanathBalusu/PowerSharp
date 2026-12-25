// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of workbooks of CSV text (T31.26.08, FR-IMP-423, SR-IMP-115).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CsvReaderTests
{
    [TestMethod]
    [Requirement("FR-IMP-423")]
    public void FromCsv_ReadsQuotedFieldsOfRfc4180()
    {
        using Workbook workbook = Read("Name,\"Say \"\"hi\"\"\"\r\n\"a, b\",\"two\r\nlines\"\n,last");
        WorkbookSheet sheet = workbook.Worksheets.Single();

        Assert.AreEqual("Sheet1", sheet.Name);
        Assert.AreEqual("Name|Say \"hi\"|a, b|two\r\nlines||last", string.Join('|', workbook.GetRange("A1:B3").Cells.Select(static cell => cell.FormattedText)));
        Assert.AreEqual(new CellAddress(2, 1), sheet.UsedRangeEnd);
        Assert.IsTrue(workbook.IsCsv);
        Assert.IsEmpty(sheet.Charts);
        Assert.AreEqual("Data", FromText("1", new CsvOptions { SheetName = "Data" }).Worksheets[0].Name);
    }

    [TestMethod]
    [Requirement("FR-IMP-423")]
    [DataRow("a,b\nc,d", ',')]
    [DataRow("a;b;c\n1,5;2,5;3,5", ';')]
    [DataRow("a\tb, c\n1\t2", '\t')]
    [DataRow("a|b\n1|2", '|')]
    [DataRow("\"a;b;c;d\",x\n1,2", ',')]
    [DataRow("only", ',')]
    [DataRow("", ',')]
    [DataRow("a,b;c;d\n1;2;3\n4;5;6", ';')]
    public void Delimiter_IsFoundInTheFirstLines(string text, char expected)
    {
        Assert.AreEqual(expected, CsvReader.DetectDelimiter(text, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [Requirement("FR-IMP-423")]
    public void Delimiter_ThatIsSetCounts()
    {
        using Workbook workbook = FromText("a;b,c", new CsvOptions { Delimiter = ',' });

        Assert.AreEqual("a;b|c", string.Join('|', workbook.GetRange("A1:B1").Cells.Select(static cell => cell.FormattedText)));
    }

    [TestMethod]
    [Requirement("FR-IMP-423")]
    [DataRow("12", 12d)]
    [DataRow("-1.5", -1.5)]
    [DataRow(" 2 ", 2d)]
    [DataRow("1E3", 1000d)]
    [DataRow("0", 0d)]
    [DataRow("0.5", 0.5)]
    [DataRow("1,234,567.8", 1_234_567.8)]
    [DataRow("007", null)]
    [DataRow("1,2", null)]
    [DataRow("12,34", null)]
    [DataRow("1234567890123456", null)]
    [DataRow("12 kg", null)]
    [DataRow("NaN", null)]
    [DataRow("2024-01-02", null)]
    [DataRow("", null)]
    public void Fields_AreNumbersOnlyWhenNothingIsLost(string field, double? expected)
    {
        Assert.AreEqual(expected, CsvReader.TryParseNumber(field, CultureInfo.InvariantCulture, out double number) ? number : null);
    }

    [TestMethod]
    [Requirement("FR-IMP-423")]
    public void Culture_TellsHowNumbersAreWritten()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        using Workbook workbook = FromText("1.234,5;1,5;1.5", new CsvOptions { Culture = culture });

        CollectionAssert.AreEqual(
            new[] { CellValue.FromNumber(1234.5), CellValue.FromNumber(1.5), CellValue.FromText("1.5") }, workbook.GetRange("A1:C1").Cells.Select(static cell => cell.Value).ToArray());
    }

    [TestMethod]
    [Requirement("SR-IMP-115")]
    public void Encoding_IsThatOfTheByteOrderMarkOrUtf8()
    {
        foreach (Encoding encoding in new Encoding[] { new UTF8Encoding(false), new UTF8Encoding(true), Encoding.Unicode, Encoding.BigEndianUnicode })
        {
            using var stream = new MemoryStream([.. encoding.GetPreamble(), .. encoding.GetBytes("Größe,€\n1,2")]);
            using var workbook = Workbook.FromCsv(stream);

            Assert.AreEqual("Größe|€|1|2", string.Join('|', workbook.GetRange("A1:B2").Cells.Select(static cell => cell.FormattedText)), encoding.WebName);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-423")]
    public void DamagedAndLargeText_IsRefused()
    {
        Assert.ThrowsExactly<CorruptDocumentException>(() => Read("a,\"b"));
        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => FromText("1,2,3", new CsvOptions { Limits = new WorkbookLimits { MaxCellsRead = 2 } }));
        Assert.AreEqual("WorkbookLimits.MaxCellsRead", error.LimitId.Name);
        Assert.ThrowsExactly<ArgumentException>(() => FromText("a", new CsvOptions { Delimiter = '"' }));
        Assert.ThrowsExactly<ArgumentException>(() => FromText("a", new CsvOptions { SheetName = "a/b" }));
        Assert.ThrowsExactly<ArgumentNullException>(() => Workbook.FromCsv((TextReader)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Workbook.FromCsv((Stream)null!));
    }

    private static Workbook Read(string text)
    {
        return FromText(text, null);
    }

    private static Workbook FromText(string text, CsvOptions? options)
    {
        using var reader = new StringReader(text);
        return Workbook.FromCsv(reader, options);
    }
}
