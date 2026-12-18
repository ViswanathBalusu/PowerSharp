// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.FileStructure;

/// <summary>
/// Tests of <see cref="StartXrefLocator"/> (T31.03.02, FR-IMP-040): the last <c>startxref</c> in the final 1,024 bytes, the further search up to
/// <see cref="PdfImportLimits.MaxTrailerScanBytes"/>, and the damage that makes the file need repair. Files come from <see cref="PdfTestFileBuilder"/>
/// and <see cref="PdfDamage"/>, whose expectations are written by the builder; boundary cases are text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-040")]
public sealed class StartXrefLocatorTests
{
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);

    private ImportDiagnosticAggregator _aggregator = null!;

    [TestInitialize]
    public void Initialize()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        _aggregator = new ImportDiagnosticAggregator(reporter, "test");
    }

    private int Recovered => _aggregator.GetCount(s_ps3104);

    private static byte[] Bytes(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private bool Find(ReadOnlySpan<byte> file, out PdfStartXref result, PdfImportLimits? limits = null)
    {
        return StartXrefLocator.TryFind(file, limits, _aggregator, out result);
    }

    [TestMethod]
    public void IntactFile_FindsTheKeywordAndTheOffsetTheBuilderWrote()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        PdfExpectedRevision revision = file.Revisions[0];

        Assert.IsTrue(Find(file.Bytes.Span, out PdfStartXref result));

        Assert.AreEqual(revision.StartXrefValue, result.Offset);
        Assert.AreEqual(revision.XrefOffset, result.Offset);
        Assert.AreEqual(revision.StartXrefKeywordOffset, result.KeywordOffset);
        Assert.IsFalse(result.BeyondFinalWindow);
        Assert.AreEqual(0, Recovered);
    }

    [TestMethod]
    public void IncrementalFile_FindsTheNewestSection()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal()
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(5, "(five)")
            .BeginRevision(PdfXrefForm.Stream)
            .AddObject(6, "(six)")
            .Build();
        PdfExpectedRevision newest = file.Revisions[^1];

        Assert.IsTrue(Find(file.Bytes.Span, out PdfStartXref result));

        Assert.AreEqual(3, file.Revisions.Count);
        Assert.AreEqual(newest.XrefOffset, result.Offset);
        Assert.AreEqual(newest.StartXrefKeywordOffset, result.KeywordOffset);
        Assert.AreNotEqual(file.Revisions[0].XrefOffset, result.Offset);
    }

    [TestMethod]
    public void Garbage_AfterTheEndOfFileMarker_WithinTheFinalWindow_IsSkipped()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        byte[] padded = [.. file.Bytes.ToArray(), .. Bytes(new string('\0', 300))];

        Assert.IsTrue(Find(padded, out PdfStartXref result));

        Assert.AreEqual(file.Revisions[0].XrefOffset, result.Offset);
        Assert.IsFalse(result.BeyondFinalWindow);
        Assert.AreEqual(0, Recovered);
    }

    [TestMethod]
    public void Garbage_BeyondTheFinalWindow_IsSearchedWithPS3104()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        byte[] padded = [.. file.Bytes.ToArray(), .. Bytes(new string('x', 5000))];

        Assert.IsTrue(Find(padded, out PdfStartXref result));

        Assert.AreEqual(file.Revisions[0].XrefOffset, result.Offset);
        Assert.IsTrue(result.BeyondFinalWindow);
        Assert.AreEqual(1, Recovered);
    }

    [TestMethod]
    public void Garbage_BeyondTheScanLimit_LeavesTheFileToRepair()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        byte[] padded = [.. file.Bytes.ToArray(), .. Bytes(new string('x', 5000))];
        var limits = new PdfImportLimits { MaxTrailerScanBytes = 3000 };

        Assert.IsFalse(Find(padded, out PdfStartXref _, limits));
        Assert.AreEqual(0, Recovered);

        // A limit that is exactly enough finds it.
        var enough = new PdfImportLimits { MaxTrailerScanBytes = padded.Length };
        Assert.IsTrue(Find(padded, out _, enough));
    }

    [TestMethod]
    public void ScanLimitBelowTheFinalWindow_DoesNotShortenTheWindow()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        byte[] padded = [.. file.Bytes.ToArray(), .. Bytes(new string('x', 700))];
        var limits = new PdfImportLimits { MaxTrailerScanBytes = 10 };

        Assert.IsTrue(Find(padded, out PdfStartXref result, limits));

        Assert.AreEqual(file.Revisions[0].XrefOffset, result.Offset);
        Assert.IsFalse(result.BeyondFinalWindow);
    }

    [TestMethod]
    public void FinalWindow_StartsExactly1024BytesFromTheEnd()
    {
        // "startxref\n0\n" is 12 bytes; the tail after it is padded so that the keyword starts 1,024 bytes from the end, then 1,025.
        byte[] inside = Bytes("%PDF-1.7\n" + "startxref\n0\n" + new string(' ', 1024 - 12));
        byte[] outside = Bytes("%PDF-1.7\n" + "startxref\n0\n" + new string(' ', 1025 - 12));

        Assert.AreEqual(1024, inside.Length - 9);
        Assert.IsTrue(Find(inside, out PdfStartXref first));
        Assert.IsFalse(first.BeyondFinalWindow);
        Assert.AreEqual(9L, first.KeywordOffset);
        Assert.AreEqual(0, Recovered);

        Assert.IsTrue(Find(outside, out PdfStartXref second));
        Assert.IsTrue(second.BeyondFinalWindow);
        Assert.AreEqual(1, Recovered);
    }

    [TestMethod]
    public void LastKeywordCounts_NotAnEarlierOne()
    {
        byte[] file = Bytes("%PDF-1.7\nstartxref\n3\n%%EOF\nmore content here\nstartxref\n20\n%%EOF\n");

        Assert.IsTrue(Find(file, out PdfStartXref result));

        Assert.AreEqual(20L, result.Offset);
        Assert.AreEqual((long)Encoding.Latin1.GetString(file).LastIndexOf("startxref", StringComparison.Ordinal), result.KeywordOffset);
    }

    [TestMethod]
    [DataRow("startxref\n12\n%%EOF", 12L)]
    [DataRow("startxref\r\n12\r\n%%EOF\r\n", 12L)]
    [DataRow("startxref 12 %%EOF", 12L)]
    [DataRow("startxref\n\n  12", 12L)]
    [DataRow("startxref\n12%%EOF", 12L)]
    [DataRow("startxref\n0000000012\n", 12L)]
    [DataRow("startxref\n012345678901234567890\n", -1L, DisplayName = "21 digits, however many zeros")]
    [DataRow("startxref\n99999999999999999999\n", -1L, DisplayName = "20 digits")]
    [DataRow("startxref\n9223372036854775807\n", -1L, DisplayName = "long.MaxValue is beyond the file")]
    [DataRow("startxref\n", -1L, DisplayName = "no number")]
    [DataRow("startxref\n%%EOF\n", -1L, DisplayName = "no number before the marker")]
    [DataRow("startxref\n-12\n", -1L, DisplayName = "negative number")]
    [DataRow("startxref\nabc\n", -1L, DisplayName = "not a number")]
    [DataRow("startxref\n9999\n%%EOF\n", -1L, DisplayName = "offset beyond the end of the file")]
    [DataRow("startxref", -1L, DisplayName = "keyword at the very end")]
    [DataRow("no keyword in this file at all", -1L, DisplayName = "no keyword")]
    [DataRow("", -1L, DisplayName = "empty file")]
    public void Offsets_AreReadOrRejected(string suffix, long expected)
    {
        // Pad in front so that offsets up to 20 are inside the file; the keyword is always in the final window.
        byte[] file = Bytes(new string('p', 30) + suffix);

        bool found = Find(file, out PdfStartXref result);

        Assert.AreEqual(expected >= 0, found);
        if (found)
        {
            Assert.AreEqual(expected, result.Offset);
        }
        else
        {
            Assert.AreEqual(default(PdfStartXref), result);
        }
    }

    [TestMethod]
    public void LastKeywordWithoutAnOffset_DoesNotFallBackToAnEarlierKeyword()
    {
        // An earlier keyword names an older section: reading it would silently drop the newest changes, so the file is left to repair.
        byte[] file = Bytes(new string('p', 30) + "startxref\n5\n%%EOF\nstartxref\n");

        Assert.IsFalse(Find(file, out _));
    }

    [TestMethod]
    public void BuilderDamage_StartXrefRemoved_IsNotFound()
    {
        PdfTestFile damaged = PdfDamage.RemoveStartXref(PdfTestFileBuilder.CreateMinimal().Build());

        Assert.IsTrue(damaged.RequiresRepair);
        Assert.IsFalse(Find(damaged.Bytes.Span, out _));
    }

    [TestMethod]
    public void BuilderDamage_TruncatedAfterTheKeyword_IsNotFound()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfExpectedRevision revision = intact.Revisions[0];

        PdfTestFile atNumber = PdfDamage.Truncate(intact, (int)revision.StartXrefValueOffset);
        PdfTestFile insideKeyword = PdfDamage.Truncate(intact, (int)revision.StartXrefKeywordOffset + 5);

        Assert.IsFalse(Find(atNumber.Bytes.Span, out _));
        Assert.IsFalse(Find(insideKeyword.Bytes.Span, out _));
    }

    [TestMethod]
    public void BuilderDamage_TruncatedInsideTheNumber_GivesAnOffsetThatIsNotASection()
    {
        // The cut leaves the first digit of the number: a number that is in the file, which the table reader then finds is not a section.
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfExpectedRevision revision = intact.Revisions[0];
        Assert.IsTrue(revision.StartXrefValueWidth >= 2);
        string digits = revision.XrefOffset.ToString(CultureInfo.InvariantCulture);
        PdfTestFile cut = PdfDamage.Truncate(intact, (int)revision.StartXrefValueOffset + 1);

        Assert.IsTrue(Find(cut.Bytes.Span, out PdfStartXref result));

        Assert.AreEqual(long.Parse(digits[..1], CultureInfo.InvariantCulture), result.Offset);
        Assert.AreNotEqual(revision.XrefOffset, result.Offset);
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var guard = new LimitGuard(reporter, CancellationToken.None);
        Assert.AreNotEqual(XrefTableStatus.Read, XrefTableReader.TryRead(cut.Bytes.Span, result.Offset, null, guard, null, out _));
    }

    [TestMethod]
    public void BuilderDamage_ShiftedFile_ReturnsTheStaleOffset()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfTestFile shifted = PdfDamage.ShiftOffsets(intact, 10);

        Assert.IsTrue(Find(shifted.Bytes.Span, out PdfStartXref result));

        // The keyword moved with the file; the number it states did not.
        Assert.AreEqual(intact.Revisions[0].XrefOffset, result.Offset);
        Assert.AreEqual(intact.Revisions[0].StartXrefKeywordOffset + 10, result.KeywordOffset);
    }

    [TestMethod]
    public void OffsetOnTheTableReader_ReadsTheSectionTheBuilderWrote()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var guard = new LimitGuard(reporter, CancellationToken.None);

        Assert.IsTrue(Find(file.Bytes.Span, out PdfStartXref result));
        XrefTableStatus status = XrefTableReader.TryRead(file.Bytes.Span, result.Offset, null, guard, null, out XrefTableSection? section);

        Assert.AreEqual(XrefTableStatus.Read, status);
        Assert.AreEqual(file.Revisions[0].Entries.Count, section!.Entries.Count);
    }
}
