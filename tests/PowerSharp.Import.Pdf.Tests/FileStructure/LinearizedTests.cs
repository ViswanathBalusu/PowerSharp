// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.FileStructure;

/// <summary>Tests of linearized files and of <see cref="DocumentOpenResult.Repaired"/> (T31.03.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-047")]
[Requirement("FR-IMP-054")]
public sealed class LinearizedTests
{
    private readonly PdfOpenContext _context = new();

    // ISO 32000-2 annex F: the section of the first page comes first and leads to the section of the rest at the end; startxref names the first one.
    private static string Linearized()
    {
        var text = new StringBuilder("%PDF-1.4\n");
        int parameters = Mark(text, "5 0 obj << /Linearized 1 /L 0000 /H [0000 0010] /O 6 /E 0000 /N 2 /T 0000 >> endobj\n");
        int first = text.Length;
        text.Append("xref\n5 5\n");
        int table = text.Length;
        text.Append(string.Concat(System.Linq.Enumerable.Repeat("0000000000 00000 n \n", 5)));
        text.Append("trailer << /Size 10 /Root 7 0 R /Prev 0000 >>\nstartxref\n0\n%%EOF\n");
        int[] firstPage =
        [
            parameters,
            Mark(text, "6 0 obj << /Type /Page /Parent 1 0 R /Contents 8 0 R >> endobj\n"),
            Mark(text, "7 0 obj << /Type /Catalog /Pages 1 0 R >> endobj\n"),
            Mark(text, "8 0 obj << /Length 3 >> stream\nq Q\nendstream endobj\n"),
            Mark(text, "9 0 obj << /Length 10 /S 2 >> stream\n<<<<((((%%\nendstream endobj\n"),
        ];
        int[] rest =
        [
            Mark(text, "1 0 obj << /Type /Pages /Kids [6 0 R 2 0 R] /Count 2 >> endobj\n"),
            Mark(text, "2 0 obj << /Type /Page /Parent 1 0 R >> endobj\n"),
            Mark(text, "3 0 obj (three) endobj\n"),
            Mark(text, "4 0 obj (four) endobj\n"),
        ];
        int main = text.Length;
        text.Append("xref\n0 5\n0000000000 65535 f \n");
        foreach (int offset in rest)
        {
            text.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer << /Size 5 >>\nstartxref\n{first}\n%%EOF\n");
        for (int i = 0; i < firstPage.Length; i++)
        {
            string entry = firstPage[i].ToString("D10", CultureInfo.InvariantCulture);
            text.Remove(table + (20 * i), entry.Length).Insert(table + (20 * i), entry);
        }

        return text.ToString().Replace("/Prev 0000", "/Prev " + main.ToString("D4", CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static int Mark(StringBuilder text, string part)
    {
        int offset = text.Length;
        text.Append(part);
        return offset;
    }

    private static void AssertAllObjects(DocumentOpenResult result)
    {
        Assert.AreEqual("7 0 R", result.Root.ToString());
        Assert.AreEqual("<7468726565>", PdfOpenContext.Text(result.Store.Resolve(new PdfReference(3, 0))));
        PdfArray kids = result.Store.Resolve(result.Catalog.Get("Pages"u8)).AsDictionary()!.Get("Kids"u8)!.AsArray()!;
        foreach (PdfObject kid in kids.Items)
        {
            Assert.AreEqual("Page", result.Store.Resolve(kid).AsDictionary()!.Get("Type"u8)!.AsName()!.Text);
        }
    }

    [TestMethod]
    public void ALinearizedFile_ReadsLikeAnother()
    {
        using DocumentOpenResult result = _context.Open(Encoding.Latin1.GetBytes(Linearized()));

        AssertAllObjects(result);
        Assert.IsFalse(result.Repaired);
        Assert.AreEqual(0, result.RecoveredCount);
        Assert.AreEqual(0, _context.Aggregator.Counts.Count, "The hint stream, which is not valid, is not read.");
    }

    [TestMethod]
    public void ACutLinearizedFile_IsRepaired()
    {
        // Without its last section the file ends after the first page; the startxref that is left is 0.
        string file = Linearized();
        string cut = file[..file.LastIndexOf("xref\n0 5", StringComparison.Ordinal)];
        using DocumentOpenResult result = _context.Open(Encoding.Latin1.GetBytes(cut));

        AssertAllObjects(result);
        Assert.IsTrue(result.Repaired);
        Assert.AreEqual(9, result.RecoveredCount);
        Assert.AreEqual(1, _context.Count("PS3101"));
    }
}
