// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Tests.Security;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.FileStructure;

/// <summary>Tests of the repair (T31.03.06): every damage of <see cref="PdfDamage"/> in every form of file, trailers that are lost, and the limits.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-046")]
[Requirement("FR-IMP-050")]
[Requirement("FR-IMP-051")]
[Requirement("FR-IMP-052")]
[Requirement("FR-IMP-053")]
[Requirement("FR-IMP-032")]
public sealed class RepairTests
{
    private const string Pages = "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj 3 0 obj << /Type /Page /Parent 2 0 R >> endobj ";
    private const string Catalog = "1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj ";

    private readonly PdfOpenContext _context = new();

    private static PdfTestFile Build(PdfXrefForm form)
    {
        var builder = PdfTestFileBuilder.CreateMinimal(form);
        if (form != PdfXrefForm.Table)
        {
            builder.AddObjectStream(5, [(6, "(six)"), (7, "<< /Seven 7 >>")], flate: true);
        }

        builder.AddObject(9, "<< /Producer (P) >>").SetInfo(9).BeginRevision(form).AddStream(4, string.Empty, Encoding.Latin1.GetBytes("0 0 m 5 5 l S"));
        if (form != PdfXrefForm.Table)
        {
            builder.AddObjectStream(12, [(6, "(new six)")], extends: 5);
        }

        return builder.Build();
    }

    private static byte[] Bytes(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private static string Root(DocumentOpenResult result)
    {
        return result.Root.ToString();
    }

    private void AssertRepaired(PdfTestFile file)
    {
        using DocumentOpenResult result = _context.Open(file.Bytes);
        _context.AssertObjects(file, result.Store);

        string notes = string.Join(' ', file.Notes);
        Assert.AreEqual(file.RequiresRepair, result.Repaired, notes);
        Assert.AreEqual(file.RequiresRepair ? 1 : 0, _context.Count("PS3101"), notes);
        Assert.AreEqual(file.RootNumber, result.Root.ObjectNumber, notes);
        Assert.AreEqual("<</Producer <50>>>", PdfOpenContext.Text(result.Store.Resolve(result.Info)), notes);
    }

    [TestMethod]
    [DataRow(PdfXrefForm.Table)]
    [DataRow(PdfXrefForm.Stream)]
    [DataRow(PdfXrefForm.Hybrid)]
    public void LostStartXref_IsRepaired(object form)
    {
        AssertRepaired(PdfDamage.RemoveStartXref(Build((PdfXrefForm)form)));
    }

    [TestMethod]
    [DataRow(PdfXrefForm.Table)]
    [DataRow(PdfXrefForm.Stream)]
    [DataRow(PdfXrefForm.Hybrid)]
    public void LostTrailer_IsRepaired(object form)
    {
        AssertRepaired(PdfDamage.RemoveTrailer(Build((PdfXrefForm)form)));
    }

    [TestMethod]
    [DataRow(PdfXrefForm.Table)]
    [DataRow(PdfXrefForm.Stream)]
    [DataRow(PdfXrefForm.Hybrid)]
    public void ShiftedOffsets_AreRepaired(object form)
    {
        AssertRepaired(PdfDamage.ShiftOffsets(Build((PdfXrefForm)form), 17));
    }

    [TestMethod]
    [DataRow(PdfXrefForm.Table)]
    [DataRow(PdfXrefForm.Stream)]
    [DataRow(PdfXrefForm.Hybrid)]
    public void CutFiles_AreRepaired(object form)
    {
        PdfTestFile file = Build((PdfXrefForm)form);
        AssertRepaired(PdfDamage.Truncate(file, (int)file.Revisions[^1].TrailerEnd));
    }

    [TestMethod]
    [DataRow(PdfXrefForm.Table)]
    [DataRow(PdfXrefForm.Stream)]
    [DataRow(PdfXrefForm.Hybrid)]
    public void MissingEndObj_IsTolerated(object form)
    {
        PdfTestFile file = Build((PdfXrefForm)form);
        AssertRepaired(PdfDamage.RemoveEndObj(PdfDamage.RemoveEndObj(file, 2), 4));
    }

    [TestMethod]
    [DataRow(PdfXrefForm.Table)]
    [DataRow(PdfXrefForm.Stream)]
    [DataRow(PdfXrefForm.Hybrid)]
    public void SeveralDamages_AreRepaired(object form)
    {
        PdfTestFile file = Build((PdfXrefForm)form);
        foreach (int number in file.Definitions.Where(static item => item.Role == PdfObjectRole.Plain).Select(static item => item.Number).Distinct())
        {
            file = PdfDamage.RemoveEndObj(file, number);
        }

        AssertRepaired(PdfDamage.RemoveStartXref(PdfDamage.WrongLength(PdfDamage.ShiftOffsets(file, 40), 4, 3)));
    }

    [TestMethod]
    [DataRow(3L)]
    [DataRow(9_999_999_999L)]
    [DataRow(-1L)]
    public void OneWrongEntry_IsRepairedAlone(long offset)
    {
        PdfTestFile file = Build(PdfXrefForm.Table);
        long other = offset < 0 ? file.Definitions.Single(static item => item.Number == 2).Offset : offset;
        PdfTestFile damaged = PdfDamage.RedirectTableEntry(file, 3, other);

        using DocumentOpenResult result = _context.Open(damaged.Bytes);
        Assert.IsFalse(result.Repaired, "Nothing has asked for the object yet.");
        _context.AssertObjects(damaged, result.Store);

        Assert.IsTrue(result.Repaired);
        Assert.AreEqual(1, _context.Count("PS3101"));
        Assert.AreEqual(5, result.RecoveredCount);
    }

    [TestMethod]
    public void TheMessage_NamesTheNumberOfObjects()
    {
        using (_context.Open(Bytes(Catalog + Pages)))
        {
            _ = _context.Aggregator.Complete();
        }

        Diagnostic diagnostic = _context.Sink.Diagnostics.Single(static item => item.Code.Value == "PS3101");
        Assert.AreEqual("Cross-reference rebuilt by scanning; 3 objects recovered.", diagnostic.Message);
    }

    [TestMethod]
    public void WithoutATrailer_TheCatalogWithTheMostPagesIsTheRoot()
    {
        using DocumentOpenResult first = _context.Open(Bytes(
            "%PDF-1.4\n" + Pages + "4 0 obj << /Type /Catalog /Pages 5 0 R >> endobj 5 0 obj << /Kids [6 0 R 3 0 R 3 0 R 5 0 R] >> endobj 6 0 obj << >> endobj " + Catalog));
        Assert.AreEqual("4 0 R", Root(first));

        // On ties the last one.
        using DocumentOpenResult last = new PdfOpenContext().Open(Bytes("%PDF-1.4\n" + Catalog + Pages + "7 0 obj << /Type /Catalog /Pages 2 0 R >> endobj"));
        Assert.AreEqual("7 0 R", Root(last));

        // A catalog in an object stream.
        using DocumentOpenResult compressed = new PdfOpenContext().Open(Bytes(
            "%PDF-1.5\n" + Pages + "8 0 obj << /Type /ObjStm /N 1 /First 4 /Length 37 >> stream\n9 0 << /Type /Catalog /Pages 2 0 R >>\nendstream endobj"));
        Assert.AreEqual("9 0 R", Root(compressed));
    }

    [TestMethod]
    public void TheNewestTrailerThatLeadsToACatalog_IsUsed()
    {
        using DocumentOpenResult result = _context.Open(Bytes(
            Catalog + Pages + "7 0 obj << /Type /Catalog /Pages 2 0 R >> endobj 8 0 obj << /Title (T) >> endobj "
            + "trailer << /Root 1 0 R /Info 8 0 R >> trailer << /Root 3 0 R >> trailer << /Root 99 0 R >>"));

        Assert.AreEqual("1 0 R", Root(result));
        Assert.AreEqual("8 0 R", result.Info!.ToString());
        Assert.IsNull(result.Header);
        Assert.AreEqual(1, _context.Count("PS3101"));
    }

    [TestMethod]
    public void AFileInsideAStream_IsNotAPartOfTheDocument()
    {
        const string Inner = "1 0 obj << /Type /Catalog /Pages 9 0 R >> endobj 9 0 obj (inner) endobj trailer << /Root 1 0 R >> ";
        using DocumentOpenResult result = _context.Open(Bytes(
            Catalog + Pages + string.Create(CultureInfo.InvariantCulture, $"4 0 obj << /Length {Inner.Length} >> stream\n{Inner}\nendstream endobj")));

        Assert.AreEqual("<</Type /Catalog /Pages 2 0 R>>", PdfOpenContext.Text(result.Catalog));
        Assert.AreEqual(4, result.RecoveredCount);
        Assert.IsTrue(result.Store.Resolve(new PdfReference(9, 0)).IsNull);
    }

    [TestMethod]
    public void AnEncryptionDictionaryThatTheTrailerLost_IsFound()
    {
        (string encryption, string cipher) = EmptyPasswordFile.Create("owner");
        string body = Catalog + Pages + $"7 2 obj <{cipher}> endobj 8 0 obj {encryption} endobj trailer << /Root 1 0 R /Encrypt 80 0 R /ID [<{EncryptionVector.FileId}>] >>";
        using DocumentOpenResult result = _context.Open(Bytes(body));

        Assert.IsNotNull(result.Security);
        Assert.AreEqual(EncryptionVector.Text, Encoding.Latin1.GetString(result.Store.Resolve(new PdfReference(7, 2)).AsString()!.Bytes));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => new PdfOpenContext().Open(Bytes(Catalog + Pages + "trailer << /Root 1 0 R /Encrypt 80 0 R >>")));
        Assert.Contains("encryption dictionary", exception.Message);
    }

    [TestMethod]
    public void NoCatalog_IsCorrupt()
    {
        foreach (string text in (string[])["%PDF-1.7\n", "%PDF-1.7\n" + Pages, "1 0 obj << /Type /Catalog >> endobj", Catalog + "2 0 obj 5 endobj trailer << /Root 1 0 R >>"])
        {
            var context = new PdfOpenContext();
            _ = Assert.ThrowsExactly<CorruptDocumentException>(() => context.Open(Bytes(text)), text);
            Assert.AreEqual(DiagnosticSeverity.Error, context.Sink.Diagnostics.Single().Severity);
        }

        foreach (string text in (string[])[string.Empty, "PK\u0003\u0004", "obj obj 0 0 obj 1 obj 99999999999 0 obj"])
        {
            _ = Assert.ThrowsExactly<UnsupportedFormatException>(() => new PdfOpenContext().Open(Bytes(text)), text);
        }
    }

    [TestMethod]
    public void TheScan_IsBoundedAndRunsOnce()
    {
        byte[] file = Bytes(Catalog + Pages);
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => new PdfOpenContext(new PdfImportLimits { MaxRepairScanBytes = file.Length - 1 }).Open(file));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => new PdfOpenContext(new PdfImportLimits { MaxObjects = 2 }).Open(file));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => new PdfOpenContext(new PdfImportLimits { MaxFileBytes = 10 }).Open(file));

        var state = new RepairState(file, _context.Names, _context.Guard, _context.Limits);
        Assert.AreSame(state.Scan(), state.Scan());
        state.Report();
        state.Report();
        Assert.AreEqual(1, _context.Count("PS3101"));
    }

    [TestMethod]
    public void HostileFiles_CostOnePass()
    {
        // Objects that do not end, trailers that do not end, and lengths that all lead to one run of white space.
        List<string> files =
        [
            string.Concat(Enumerable.Repeat("1 0 obj <</A(", 60_000)),
            string.Concat(Enumerable.Repeat("trailer <</A(", 60_000)),
            string.Concat(Enumerable.Repeat("1 0 obj <<>>stream ", 40_000)) + new string(' ', 400_000),
            new string(' ', 800_000) + "0 obj",
            string.Concat(Enumerable.Repeat("obj ", 200_000)),
            new string('1', 800_000) + " 0 obj",
        ];
        foreach (string text in files)
        {
            var context = new PdfOpenContext();
            _ = Assert.Throws<PowerSharpException>(() => context.Open(Bytes("%PDF-1.7\n" + text)));
        }
    }
}
