// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Syntax;

/// <summary>
/// Tests of <see cref="PdfDate"/> (T31.02.06, FR-IMP-027): every optional part of <c>D:YYYYMMDDHHmmSSOHH'mm</c> (ISO 32000-2 section 7.9.4), the tolerated
/// variants and the unparseable ones. The expected values are written out as <see cref="DateTimeOffset"/> literals.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-027")]
public sealed class PdfDateTests
{
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);

    private static PdfDate Parse(string text, bool expectRecovered = false)
    {
        Assert.IsTrue(PdfDate.TryParse(text, out PdfDate date, out bool recovered), text);
        Assert.AreEqual(expectRecovered, recovered, text);
        return date;
    }

    private static DateTimeOffset At(int year, int month, int day, int hour, int minute, int second, int offsetMinutes = 0)
    {
        return new DateTimeOffset(year, month, day, hour, minute, second, TimeSpan.FromMinutes(offsetMinutes));
    }

    [TestMethod]
    public void FullDate_WithPositiveOffset()
    {
        PdfDate date = Parse("D:20231005143015+05'30");

        Assert.AreEqual(At(2023, 10, 5, 14, 30, 15, 330), date.Value);
        Assert.AreEqual(TimeSpan.FromMinutes(330), date.Value.Offset);
        Assert.IsTrue(date.HasOffset);
    }

    [TestMethod]
    public void FullDate_WithNegativeOffsetAndTheTrailingApostropheOfPdf17()
    {
        PdfDate date = Parse("D:19991231235959-08'00'");

        Assert.AreEqual(At(1999, 12, 31, 23, 59, 59, -480), date.Value);
        Assert.AreEqual(TimeSpan.FromHours(-8), date.Value.Offset);
    }

    [TestMethod]
    public void UniversalTime_IsZ()
    {
        PdfDate date = Parse("D:20231005143015Z");

        Assert.AreEqual(At(2023, 10, 5, 14, 30, 15), date.Value);
        Assert.AreEqual(TimeSpan.Zero, date.Value.Offset);
        Assert.IsTrue(date.HasOffset);
        Assert.AreEqual(At(2023, 10, 5, 14, 30, 15), Parse("D:20231005143015Z00'00'").Value);
        Assert.AreEqual(At(2023, 10, 5, 14, 30, 15), Parse("D:20231005143015Z00'00").Value);
    }

    [TestMethod]
    [DataRow("D:2023", 2023, 1, 1, 0, 0, 0)]
    [DataRow("D:202310", 2023, 10, 1, 0, 0, 0)]
    [DataRow("D:20231005", 2023, 10, 5, 0, 0, 0)]
    [DataRow("D:2023100514", 2023, 10, 5, 14, 0, 0)]
    [DataRow("D:202310051430", 2023, 10, 5, 14, 30, 0)]
    [DataRow("D:20231005143015", 2023, 10, 5, 14, 30, 15)]
    public void OptionalParts_TakeTheirDefaults(string text, int year, int month, int day, int hour, int minute, int second)
    {
        PdfDate date = Parse(text);

        Assert.AreEqual(At(year, month, day, hour, minute, second), date.Value);
        Assert.IsFalse(date.HasOffset);
    }

    [TestMethod]
    public void Offset_WithHoursOnly_HasZeroMinutes()
    {
        Assert.AreEqual(At(2023, 10, 5, 14, 0, 0, 120), Parse("D:2023100514+02").Value);
        Assert.AreEqual(At(2023, 10, 5, 14, 0, 0, -120), Parse("D:2023100514-02'").Value);
        Assert.AreEqual(At(2023, 10, 5, 0, 0, 0), Parse("D:20231005-").Value);
        Assert.IsTrue(Parse("D:20231005-").HasOffset);
    }

    [TestMethod]
    public void MissingApostrophe_IsTolerated()
    {
        Assert.AreEqual(At(2023, 10, 5, 14, 30, 15, 330), Parse("D:20231005143015+0530", expectRecovered: true).Value);
        Assert.AreEqual(At(2023, 10, 5, 14, 30, 15, -270), Parse("D:20231005143015-0430'", expectRecovered: true).Value);
    }

    [TestMethod]
    public void MissingPrefixAndWhiteSpace_AreTolerated()
    {
        Assert.AreEqual(At(2023, 10, 5, 0, 0, 0), Parse("20231005", expectRecovered: true).Value);
        Assert.AreEqual(At(2023, 10, 5, 0, 0, 0), Parse(" D:20231005\n", expectRecovered: true).Value);
    }

    [TestMethod]
    public void LeapSecond_IsTheLastSecondOfTheMinute()
    {
        Assert.AreEqual(At(2016, 12, 31, 23, 59, 59), Parse("D:20161231235960Z", expectRecovered: true).Value);
    }

    [TestMethod]
    public void ZWithAnOffset_IsUniversalTime()
    {
        PdfDate date = Parse("D:20231005143015Z05'00", expectRecovered: true);

        Assert.AreEqual(TimeSpan.Zero, date.Value.Offset);
        Assert.IsTrue(date.HasOffset);
    }

    [TestMethod]
    public void OffsetBeyondFourteenHours_IsDropped()
    {
        PdfDate date = Parse("D:20231005143015+20'00", expectRecovered: true);

        Assert.AreEqual(At(2023, 10, 5, 14, 30, 15), date.Value);
        Assert.IsFalse(date.HasOffset);
    }

    [TestMethod]
    public void OffsetThatLeavesTheRange_IsDropped()
    {
        Assert.AreEqual(At(1, 1, 1, 0, 0, 0), Parse("D:00010101000000+01'00", expectRecovered: true).Value);
        Assert.AreEqual(At(9999, 12, 31, 23, 59, 59), Parse("D:99991231235959-01'00", expectRecovered: true).Value);
        Assert.AreEqual(At(1, 1, 1, 1, 0, 0, 60), Parse("D:00010101010000+01'00").Value);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("D:")]
    [DataRow("D:23")]
    [DataRow("D:0000")]
    [DataRow("D:2023-10-05")]
    [DataRow("D:2023100")]
    [DataRow("D:20231301")]
    [DataRow("D:20230001")]
    [DataRow("D:20230230")]
    [DataRow("D:20230229")]
    [DataRow("D:2023100524")]
    [DataRow("D:202310051460")]
    [DataRow("D:20231005143061")]
    [DataRow("D:20231005143015+24'00")]
    [DataRow("D:20231005143015+05'60")]
    [DataRow("D:20231005143015+5")]
    [DataRow("D:20231005143015+05'3")]
    [DataRow("D:20231005143015+05'30x")]
    [DataRow("D:20231005143015 garbage")]
    [DataRow("D:20231005143015*")]
    [DataRow("garbage")]
    public void Unparseable_IsNotADate(string text)
    {
        Assert.IsFalse(PdfDate.TryParse(text, out _, out bool recovered), text);
        Assert.IsTrue(recovered, text);
    }

    [TestMethod]
    public void LeapDay_IsADate()
    {
        Assert.AreEqual(At(2024, 2, 29, 0, 0, 0), Parse("D:20240229").Value);
    }

    [TestMethod]
    public void Parse_ReportsPS3104_AndReturnsNullForUnparseableDates()
    {
        var aggregator = new ImportDiagnosticAggregator(new DiagnosticsReporter(new CollectingDiagnosticsSink()), "test");

        Assert.IsNotNull(PdfDate.Parse("D:2023", aggregator));
        Assert.AreEqual(0, aggregator.GetCount(s_ps3104));
        Assert.IsNull(PdfDate.Parse("D:2023-10-05", aggregator));
        Assert.AreEqual(1, aggregator.GetCount(s_ps3104));
        Assert.IsNotNull(PdfDate.Parse("20231005", aggregator));
        Assert.AreEqual(2, aggregator.GetCount(s_ps3104));
    }

    [TestMethod]
    public void Parse_StringObject_IsReadAsATextString()
    {
        byte[] utf16 = [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("D:20231005143015Z")];

        Assert.AreEqual(At(2023, 10, 5, 14, 30, 15), PdfDate.Parse(PdfString.Create(utf16, isHex: false))!.Value.Value);
        Assert.AreEqual(At(2023, 10, 5, 0, 0, 0), PdfDate.Parse(PdfString.Create("D:20231005"u8, isHex: false))!.Value.Value);
        Assert.IsNull(PdfDate.Parse(PdfString.Create("D:x"u8, isHex: false)));
    }

    [TestMethod]
    public void ToString_WritesEveryPart()
    {
        Assert.AreEqual("D:20231005143015+05'30", Parse("D:20231005143015+05'30").ToString());
        Assert.AreEqual("D:19991231235959-08'00", Parse("D:19991231235959-08'00'").ToString());
        Assert.AreEqual("D:20231005143015Z", Parse("D:20231005143015Z").ToString());
        Assert.AreEqual("D:20230101000000", Parse("D:2023").ToString());
    }
}
