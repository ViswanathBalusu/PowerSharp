// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.FileStructure;

/// <summary>Tests of <see cref="XrefStreamReader"/> (T31.03.04): field widths, <c>/Index</c>, defaults, damage, and hybrid files through the chain.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-043")]
[Requirement("FR-IMP-044")]
public sealed class XrefStreamReaderTests
{
    private readonly PdfOpenContext _context = new();

    private static byte[] File(string entries, params byte[] rows)
    {
        string head = string.Create(CultureInfo.InvariantCulture, $"%PDF-1.7\n7 0 obj\n<< {entries} /Length {rows.Length} >>\nstream\n");
        return [.. Encoding.Latin1.GetBytes(head), .. rows, .. "\nendstream\nendobj\n"u8];
    }

    private bool TryRead(byte[] file, out XrefStreamSection? section, long offset = 9)
    {
        return XrefStreamReader.Instance.TryRead(file, offset, _context.Names, _context.Guard, _context.Limits, out section);
    }

    private IReadOnlyList<XrefStreamEntry> Entries(string entries, params byte[] rows)
    {
        Assert.IsTrue(TryRead(File(entries, rows), out XrefStreamSection? section));
        Assert.AreEqual(9L, section!.Offset);
        return section.Entries;
    }

    private static byte[] BigEndian(long value, int width)
    {
        byte[] bytes = new byte[width];
        for (int i = 0; i < width; i++)
        {
            bytes[width - 1 - i] = i < 8 ? (byte)(value >> (8 * i)) : (byte)0;
        }

        return bytes;
    }

    [TestMethod]
    public void EveryCombinationOfWidths_IsRead()
    {
        for (int first = 0; first <= 8; first++)
        {
            for (int second = 0; second <= 8; second++)
            {
                for (int third = 0; third <= 8; third++)
                {
                    if (first + second + third == 0)
                    {
                        continue;
                    }

                    // The largest value of the width that still is an offset or a generation; a field of width 0 is 0.
                    long offset = second == 0 ? 0 : second >= 5 ? 0x1234567890 : (1L << (8 * second)) - 2;
                    int generation = third == 0 ? 0 : third == 1 ? 254 : 0x1234;
                    byte[] row = [.. BigEndian(1, first), .. BigEndian(offset, second), .. BigEndian(generation, third)];
                    string widths = string.Create(CultureInfo.InvariantCulture, $"[{first} {second} {third}]");

                    XrefStreamEntry entry = Entries("/Type /XRef /Size 6 /Index [5 1] /W " + widths, row).Single();

                    Assert.AreEqual(5, entry.ObjectNumber, widths);
                    Assert.AreEqual(second == 0 ? PdfXrefEntry.Free : PdfXrefEntry.InUse(offset, generation), entry.Entry, widths);
                }
            }
        }
    }

    [TestMethod]
    public void EveryType_IsRead()
    {
        IReadOnlyList<XrefStreamEntry> entries = Entries(
            "/Type /XRef /Size 9 /W [1 2 1] /Index [0 3 7 2]",
            [0, 0, 0, 255, 1, 1, 0, 3, 2, 0, 9, 4, 0, 0, 0, 1, 3, 1, 1, 1]);

        Assert.AreEqual("1 2 7 8", string.Join(' ', entries.Select(static entry => entry.ObjectNumber)));
        Assert.AreEqual(PdfXrefEntry.InUse(256, 3), entries[0].Entry);
        Assert.AreEqual(PdfXrefEntry.Compressed(9, 4), entries[1].Entry);
        Assert.AreEqual(PdfXrefEntry.Free, entries[2].Entry);
        Assert.AreEqual(PdfXrefEntry.Free, entries[3].Entry, "A type that is not defined refers to the null object.");
        Assert.AreEqual(1, _context.Count("PS3104"));
    }

    [TestMethod]
    public void IndexAndExtraFields_HaveDefaults()
    {
        // [0 Size], and a fourth field that is skipped.
        IReadOnlyList<XrefStreamEntry> entries = Entries("/Type /XRef /Size 2 /W [1 1 1 1]", [0, 0, 0, 9, 1, 20, 0, 9]);
        Assert.AreEqual(PdfXrefEntry.InUse(20, 0), entries.Single().Entry);
        Assert.AreEqual(0, _context.Count("PS3104"));

        // Rows that nothing names are tolerated; of two rows for an object the later counts.
        entries = Entries("/Type /XRef /Size 2 /W [1 1 1] /Index [1 1 1 1]", [1, 20, 0, 1, 30, 0, 1, 40, 0]);
        Assert.AreEqual(PdfXrefEntry.InUse(30, 0), entries.Single().Entry);
        Assert.AreEqual(1, _context.Count("PS3104"));
    }

    [TestMethod]
    public void NumbersOutOfRange_ReadAsFree()
    {
        byte[] huge = [255, 255, 255, 255, 255, 255, 255, 255];
        IReadOnlyList<XrefStreamEntry> entries = Entries("/Type /XRef /Size 4 /Index [1 3] /W [1 8 8]", [1, .. huge, .. new byte[8], 1, .. BigEndian(9, 8), .. huge, 2, .. huge, .. new byte[8]]);

        Assert.IsTrue(entries.All(static entry => entry.Entry == PdfXrefEntry.Free));
        Assert.AreEqual(3, _context.Count("PS3104"));
    }

    [TestMethod]
    [DataRow("/Type /XRef /Size 2")]
    [DataRow("/Type /XRef /Size 2 /W [1 1]")]
    [DataRow("/Type /XRef /Size 2 /W [0 0 0]")]
    [DataRow("/Type /XRef /Size 2 /W [1 9 1]")]
    [DataRow("/Type /XRef /Size 2 /W [1 -1 1]")]
    [DataRow("/Type /XRef /Size 2 /W [1 (1) 1]")]
    [DataRow("/Type /XRef /Size 2 /W [1 1 1] /Index 1")]
    [DataRow("/Type /XRef /Size 2 /W [1 1 1] /Index [0 1 1]")]
    [DataRow("/Type /XRef /Size 2 /W [1 1 1] /Index [-1 1]")]
    [DataRow("/Type /XRef /Size 2 /W [1 1 1] /Index [2147483647 1]")]
    [DataRow("/Type /XRef /Size 2 /W [1 1 1] /Index [0 2147483647]")]
    [DataRow("/Type /XRef /Size 3 /W [1 1 1]")]
    [DataRow("/Type /XRef /Size -1 /W [1 1 1]")]
    [DataRow("/Type /ObjStm /Size 2 /W [1 1 1]")]
    [DataRow("/Size 2 /W [1 1 1]")]
    [DataRow("/Type /XRef /Size 2 /W [1 1 1] /Filter /Unknown")]
    public void Damage_IsNotRead(string entries)
    {
        Assert.IsFalse(TryRead(File(entries, 1, 20, 0, 1, 30, 0), out XrefStreamSection? section));
        Assert.IsNull(section);
    }

    [TestMethod]
    public void OtherBytes_AreNotRead()
    {
        byte[] file = File("/Type /XRef /Size 1 /W [1 1 1]", 0, 0, 0);
        foreach (long offset in (long[])[-1, 11, file.Length, long.MaxValue])
        {
            Assert.IsFalse(TryRead(file, out _, offset));
        }

        Assert.IsFalse(TryRead(Encoding.Latin1.GetBytes("%PDF-1.7\n7 0 obj << /Type /XRef >> endobj"), out _));
    }

    [TestMethod]
    public void MoreObjectsThanTheLimit_Throws()
    {
        var context = new PdfOpenContext(new PdfImportLimits { MaxObjects = 2 });
        byte[] file = File("/Type /XRef /Size 3 /W [1 1 1]", new byte[9]);
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => XrefStreamReader.Instance.TryRead(file, 9, context.Names, context.Guard, context.Limits, out _));
    }

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    public void FilesWithStreams_ResolveEveryObject(bool compress, bool predictor, bool omitIndex)
    {
        var builder = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream);
        builder.CompressXrefStreams = compress;
        builder.UsePngPredictor = predictor;
        builder.OmitIndexWhenDefault = omitIndex;
        PdfTestFile file = builder
            .AddObjectStream(5, [(6, "(six)"), (7, "<< /Seven 7 >>")], flate: true)
            .BeginRevision(PdfXrefForm.Stream)
            .AddObject(6, "[6 6]")
            .AddFree(7, 1)
            .Build();

        using DocumentOpenResult result = _context.Open(file.Bytes);

        _context.AssertObjects(file, result.Store);
        Assert.IsFalse(result.Repaired);
    }

    [TestMethod]
    public void HybridFiles_ResolveEveryObject()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Hybrid)
            .AddObjectStream(5, [(6, "(six)"), (7, "<< /Seven 7 >>")])
            .BeginRevision(PdfXrefForm.Hybrid)
            .AddObjectStream(8, [(6, "(new six)")], extends: 5, flate: true)
            .Build();

        using DocumentOpenResult result = _context.Open(file.Bytes);

        _context.AssertObjects(file, result.Store);
        Assert.IsFalse(result.Repaired);
        Assert.AreEqual(0, _context.Aggregator.Counts.Count, "Nothing about the file is wrong.");
    }
}
