// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Import.Pdf.Tests.Limits.HostileFiles;

namespace PowerSharp.Import.Pdf.Tests.Limits;

/// <summary>
/// The structures of FR-IMP-503 that can contain themselves (T31.23.05), each with a file that nests it deeper than the limit and one whose structure comes back to itself.
/// Both end, and keep what does not depend on the nesting.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-503")]
public sealed class RecursionGuardTests
{
    private const string Limit = "PS3119";
    private const string Damage = "PS3104";

    [TestMethod]
    public void PageTree()
    {
        const int Depth = 20_000;
        byte[] deep = PdfTestDocument.File([
            ("<< /Pages 2 0 R >>", null), .. Enumerable.Range(3, Depth).Select(static next => ($"<< /Type /Pages /Kids [{next} 0 R] >>", (byte[]?)null)),
            ("<< /Type /Page /MediaBox [0 0 200 100] >>", null)]);

        Assert.AreEqual((1, 0), Import(deep, out _));
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Import(deep, out _, new() { MaxPageTreeNodes = 1_000 }));
        Assert.AreEqual("PdfImportLimits.MaxPageTreeNodes", exception.LimitId.Name);

        // A node whose children are itself, its parent and a page.
        byte[] cycle = PdfTestDocument.File(
            ("<< /Pages 2 0 R >>", null), ("<< /Type /Pages /Kids [3 0 R] >>", null), ("<< /Type /Pages /Kids [3 0 R 2 0 R 4 0 R] >>", null), ("<< /Type /Page /MediaBox [0 0 200 100] >>", null));
        Assert.AreEqual((1, 0), Import(cycle, out IReadOnlyDictionary<string, int> codes));
        Assert.IsTrue(codes.ContainsKey(Damage));
    }

    [TestMethod]
    public void Forms()
    {
        AssertKept(Limit, WithObjects(Area + "/F Do", "/XObject << /F 5 0 R >>", [.. Enumerable.Range(6, 200).Select(static next => Form(next, "/F Do"))]));
        AssertKept(Damage, WithObjects(Area + "/F Do", "/XObject << /F 5 0 R >>", Form(6, "/F Do"), Form(5, "/F Do")));
    }

    [TestMethod]
    public void Type3Glyphs()
    {
        const string Content = Area + "BT /F 9 Tf (a) Tj ET";
        AssertKept(Limit, WithObjects(Content, "/Font << /F 5 0 R >>", [.. Enumerable.Range(0, 100).SelectMany(static i => Type3(5 + (2 * i)))]), 2);
        (string Text, byte[]? Data)[] self = Type3(5);
        self[0].Text = self[0].Text.Replace("/F 7 0 R", "/F 5 0 R", StringComparison.Ordinal);
        AssertKept(Limit, WithObjects(Content, "/Font << /F 5 0 R >>", self), 2);
    }

    [TestMethod]
    public void Patterns()
    {
        const string Content = Area + "/Pattern cs /P scn 50 50 9 9 re f";
        AssertKept(Limit, WithObjects(Content, "/Pattern << /P 5 0 R >>", [.. Enumerable.Range(6, 100).Select(static next => Pattern(next))]), 2);
        AssertKept(Damage, WithObjects(Content, "/Pattern << /P 5 0 R >>", Pattern(6), Pattern(5)), 2);
    }

    [TestMethod]
    public void UsedCMaps()
    {
        // The first map has the letter A, so the text is there whatever its ancestors are.
        AssertText([.. Enumerable.Range(6, 200).Select(static next => Map(next))]);
        AssertText([Map(6), Map(5)]);

        static void AssertText((string Text, byte[]? Data)[] maps)
        {
            const string Font = "/Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /ToUnicode 5 0 R >> >>";
            byte[] file = WithObjects(Area + "BT /F 9 Tf 50 50 Td (A) Tj ET", Font, maps);
            using var presentation = Presentation.Create();
            PdfImportResult result = PdfImporter.ImportPages(presentation, file);
            Assert.AreEqual("Z", result.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.IsTextBox).TextBody!.GetPlainText());
            Assert.IsTrue(result.Report.DiagnosticCounts.ContainsKey(Damage));
        }

        static (string Text, byte[]? Data) Map(int next)
        {
            return ($"<< /UseCMap {next} 0 R >>", "begincmap 1 begincodespacerange <00> <FF> endcodespacerange 1 beginbfchar <41> <005A> endbfchar endcmap"u8.ToArray());
        }
    }

    [TestMethod]
    public void ExtendedObjectStreams()
    {
        // The content of the page is an object that the last stream of the chain holds.
        Assert.AreEqual((1, 1), Import(Chain(10, isLoop: false), out _));
        Assert.AreEqual((1, 0), Import(Chain(500, isLoop: false), out IReadOnlyDictionary<string, int> codes));
        Assert.IsTrue(codes.ContainsKey("PS3103"));
        Assert.AreEqual((1, 0), Import(Chain(10, isLoop: true), out codes));
        Assert.IsTrue(codes.ContainsKey("PS3103"));
    }

    [TestMethod]
    public void PreviousSections()
    {
        AssertKept(Limit, Sections(3_000));
        AssertKept(Damage, Sections(1, isLoop: true));
        AssertKept(Damage, Sections(10, isLoop: true));
    }

    [TestMethod]
    public void RoleMaps()
    {
        // 20 steps, of which the last one would be a figure, and a loop. The square stays a rectangle without alt text in both cases.
        const string Content = "/P << /MCID 0 >> BDC " + Area + "EMC";
        string chain = Join(20, static i => $"/R{i} /{(i == 19 ? "Figure" : $"R{i + 1}")} ");
        Assert.AreEqual((1, 1), Import(TaggedFile.Create(Content, TaggedFile.E("R0", 0), $"/RoleMap << {chain} >>"), out _));
        AssertKept(Damage, TaggedFile.Create(Content, TaggedFile.E("R0", 0), "/RoleMap << /R0 /R1 /R1 /R2 /R2 /R1 >>"));
    }

    [TestMethod]
    public void StructureElements()
    {
        TagNode deep = TaggedFile.E("P", 0);
        for (int i = 0; i < 1_000; i++)
        {
            deep = TaggedFile.E("Div", deep);
        }

        const string Content = "/P << /MCID 0 >> BDC " + Area + "EMC";
        AssertKept(Damage, TaggedFile.Create(Content, deep));
    }

    [TestMethod]
    public void OutlineTrees()
    {
        var options = new PdfImportOptions { OutlinesToSections = true };

        // Item 3 comes after itself, and has itself as its child.
        byte[] cycle = PdfPagesFile.Create("/Outlines << /First 3 0 R >>", [(Area, string.Empty)], ("<< /Title (a) /Dest [10 0 R /Fit] /Next 4 0 R /First 3 0 R >>", null), ("<< /Title (b) /Next 3 0 R >>", null));
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, cycle, options);
        Assert.AreEqual("a", presentation.Sections.Single().Name);
        Assert.AreEqual(1, result.Report.DiagnosticCounts[Damage]);

        // Only the items at the top are read, so the depth of the tree does not matter.
        const int Depth = 20_000;
        byte[] deep = PdfTestDocument.File([
            ("<< /Pages 2 0 R /Outlines << /First 4 0 R >> >>", null), ("<< /Type /Pages /Kids [3 0 R] >>", null), ("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] >>", null),
            .. Enumerable.Range(5, Depth).Select(static next => ($"<< /Title (x) /Dest [3 0 R /Fit] /First {next} 0 R >>", (byte[]?)null)), ("null", null)]);
        using var other = Presentation.Create();
        _ = PdfImporter.ImportPages(other, deep, options);
        Assert.AreEqual("x", other.Sections.Single().Name);
    }

    private static (int Pages, int Shapes) Import(byte[] file, out IReadOnlyDictionary<string, int> codes, PdfImportLimits? limits = null)
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, file, new PdfImportOptions { Limits = limits ?? PdfImportLimits.Default });
        codes = result.Report.DiagnosticCounts;
        return (result.Slides.Count, result.Slides.Sum(static slide => slide.Shapes.Shapes.Count));
    }

    // The square of the page is there, and what nests is at most one more shape.
    private static void AssertKept(string code, byte[] file, int most = 1)
    {
        (int pages, int shapes) = Import(file, out IReadOnlyDictionary<string, int> codes);
        Assert.AreEqual(1, pages);
        Assert.IsTrue(shapes >= 1 && shapes <= most, $"{shapes} shapes.");
        Assert.IsTrue(codes.ContainsKey(code), string.Join(' ', codes.Keys));
    }

    // Object 5 is in the last of the streams from object 6 on, but the cross-reference stream says that it is in the first one.
    private static byte[] Chain(int count, bool isLoop)
    {
        const int First = 6;
        var file = new StringBuilder("%PDF-1.7\n");
        List<int> offsets = [];
        Add("<< /Type /Catalog /Pages 2 0 R >>");
        Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents 5 0 R >>");
        Add($"<< /Length {Area.Length} >> stream\n{Area}\nendstream");
        offsets.Add(-1);
        for (int i = 0; i < count; i++)
        {
            bool isLast = i == count - 1;
            string data = isLast && !isLoop ? "5 0 [4 0 R]" : "9999 0 null";
            Add($"<< /Type /ObjStm /N 1 /First {data.IndexOfAny(['[', 'n'])} /Length {data.Length} {(isLast ? isLoop ? $"/Extends {First} 0 R" : string.Empty : $"/Extends {First + i + 1} 0 R")} >>"
                + $" stream\n{data}\nendstream");
        }

        int own = file.Length;
        offsets.Add(own);
        string entries = "00000000000000" + string.Concat(offsets.Select(static offset => offset < 0 ? $"02{First:X8}0000" : $"01{offset:X8}0000")) + ">";
        _ = file.Append(CultureInfo.InvariantCulture, $"{offsets.Count} 0 obj << /Type /XRef /Size {offsets.Count + 1} /W [1 4 2] /Root 1 0 R /Filter /ASCIIHexDecode /Length {entries.Length} >> stream\n{entries}\nendstream endobj\n")
            .Append(CultureInfo.InvariantCulture, $"startxref\n{own}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(file.ToString());

        void Add(string text)
        {
            offsets.Add(file.Length);
            _ = file.Append(CultureInfo.InvariantCulture, $"{offsets.Count} 0 obj {text} endobj\n");
        }
    }
}
