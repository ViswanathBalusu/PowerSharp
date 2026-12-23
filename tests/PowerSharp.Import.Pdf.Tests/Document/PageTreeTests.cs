// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Document;

/// <summary>Tests of <see cref="PageTree"/> and <see cref="PdfPage"/> (T31.06.01): order, depth, cycles, inheritance, limits and page content.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-100")]
[Requirement("FR-IMP-104")]
public sealed class PageTreeTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";

    private static string Numbers(PdfTestDocument document)
    {
        return string.Join(' ', document.Document.Pages.Pages.Select(static page => page.Reference?.ObjectNumber ?? 0));
    }

    [TestMethod]
    public void Pages_AreInOrderDepthFirst()
    {
        // A wrong /Count means nothing.
        using var document = PdfTestDocument.Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 7 0 R] /Count 2000000000 >>",
            "<< /Type /Page >>",
            "<< /Type /Pages /Kids [5 0 R 6 0 R] /Count -1 >>",
            "<< /Type /Page >>",
            "<< /Type /Pages /Kids [] >>",
            "<< /Type /Page >>");

        Assert.AreEqual("3 5 7", Numbers(document));
        Assert.AreEqual(1, document.Document.Pages.IndexOf(new PdfReference(5, 0)));
        Assert.AreEqual(-1, document.Document.Pages.IndexOf(new PdfReference(4, 0)));
        Assert.AreEqual(0, document.Count("PS3104"));
    }

    [TestMethod]
    public void AVeryDeepTree_IsRead()
    {
        const int Depth = 5000;
        List<string> objects = [Catalog];
        for (int i = 0; i < Depth; i++)
        {
            objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{i + 3} 0 R] >>"));
        }

        objects.Add("<< /Type /Page >>");
        using var document = PdfTestDocument.Open([.. objects]);
        Assert.AreEqual(1, document.Document.Pages.Pages.Count);
    }

    [TestMethod]
    public void Cycles_End()
    {
        using var document = PdfTestDocument.Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 2 0 R 4 0 R 3 0 R] >>",
            "<< /Type /Page >>",
            "<< /Type /Pages /Kids [2 0 R 4 0 R 5 0 R] >>",
            "<< /Type /Page >>");

        Assert.AreEqual("3 5 3", Numbers(document), "A page may be listed twice.");
        Assert.AreEqual(0, document.Document.Pages.IndexOf(new PdfReference(3, 0)));
        Assert.AreEqual(3, document.Count("PS3104"));
    }

    [TestMethod]
    public void DamagedNodes_AreTolerated()
    {
        using var document = PdfTestDocument.Open(
            Catalog,
            "<< /Kids [<< /Type /Page >> 9 0 R 5 3 0 R << /Type /Pages >> << /MediaBox [0 0 1 1] >>] >>",
            "<< /Type /Page /Kids [2 0 R] >>");

        Assert.AreEqual("0 3 0", Numbers(document));
        Assert.AreEqual(1, document.Count("PS3103"), "Object 9 is missing.");
        Assert.AreEqual(4, document.Count("PS3104"), "The root without a type, the number, the node without kids and the page without a type.");
    }

    [TestMethod]
    public void Attributes_AreInherited()
    {
        using var document = PdfTestDocument.Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /MediaBox [0 0 1 1] /Rotate 90 /Resources << /A 1 >> /CropBox 6 0 R >>",
            "<< /Type /Page >>",
            "<< /Type /Pages /Kids [5 0 R] /MediaBox [0 0 2 2] /Rotate null >>",
            "<< /Type /Page /Resources 7 0 R /CropBox [0 0 3 3] >>",
            "[0 0 4 4]",
            "<< /B 2 >>");
        IReadOnlyList<PdfPage> pages = document.Document.Pages.Pages;

        Assert.AreEqual("[0 0 1 1]", PdfOpenContext.Text(pages[0].MediaBox!));
        Assert.AreEqual("6 0 R", pages[0].CropBox!.ToString());
        Assert.AreEqual("90", pages[0].Rotate!.ToString());
        Assert.AreEqual("<</A 1>>", PdfOpenContext.Text(pages[0].Resources));

        Assert.AreEqual("[0 0 2 2]", PdfOpenContext.Text(pages[1].MediaBox!));
        Assert.AreEqual("[0 0 3 3]", PdfOpenContext.Text(pages[1].CropBox!));
        Assert.AreEqual("90", pages[1].Rotate!.ToString(), "Null is like an absent entry.");
        Assert.AreEqual("<</B 2>>", PdfOpenContext.Text(pages[1].Resources));
    }

    [TestMethod]
    public void MoreNodesThanTheLimit_Throws()
    {
        string[] objects = [Catalog, "<< /Type /Pages /Kids [3 0 R 3 0 R 3 0 R] >>", "<< /Type /Page >>"];
        (string, byte[]?)[] file = Array.ConvertAll(objects, static text => (text, (byte[]?)null));
        using var enough = PdfTestDocument.Open(new PdfImportLimits { MaxPageTreeNodes = 4 }, file);
        Assert.AreEqual(3, enough.Document.Pages.Pages.Count);

        using var few = PdfTestDocument.Open(new PdfImportLimits { MaxPageTreeNodes = 3 }, file);
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => few.Document.Pages);
    }

    [TestMethod]
    [DataRow("/Contents 4 0 R", "one")]
    [DataRow("/Contents [4 0 R 5 0 R 9 0 R 4 0 R]", "one two one ")]
    [DataRow("/Contents []", "")]
    [DataRow("", "")]
    [DataRow("/Contents 9 0 R", "")]
    [DataRow("/Contents (text)", "")]
    public void Content_IsJoined(string entries, string expected)
    {
        using var document = PdfTestDocument.Open(
            null, (Catalog, null), ("<< /Type /Pages /Kids [3 0 R] >>", null), ($"<< /Type /Page {entries} >>", null), ("<< >>", "one"u8.ToArray()), ("<< >>", "two"u8.ToArray()));

        PdfPage page = document.Document.Pages.Pages.Single();
        Assert.AreEqual(expected, Encoding.Latin1.GetString(page.ReadContent(document.Document.Streams).Span));
    }

    [TestMethod]
    public void Content_IsCutAtTheLimitOfAStream()
    {
        (string, byte[]?)[] objects =
        [
            (Catalog, null), ("<< /Type /Pages /Kids [3 0 R] >>", null), ("<< /Type /Page /Contents [4 0 R 4 0 R 4 0 R] >>", null), ("<< >>", "12345678"u8.ToArray()),
        ];
        using var document = PdfTestDocument.Open(new PdfImportLimits { MaxStreamDecodedBytes = 12 }, objects);

        Assert.AreEqual("12345678 123", Encoding.Latin1.GetString(document.Document.Pages.Pages.Single().ReadContent(document.Document.Streams).Span));
        Assert.AreEqual(1, document.Count("PS3119"));
    }
}
