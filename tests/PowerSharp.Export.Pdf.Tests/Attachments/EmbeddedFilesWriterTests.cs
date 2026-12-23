// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.Export.Pdf.Attachments;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;

namespace PowerSharp.Export.Pdf.Tests.Attachments;

/// <summary>T27.19.02: embedded OLE objects as files of the PDF.</summary>
[TestClass]
public sealed class EmbeddedFilesWriterTests
{
    private static readonly byte[] s_figures = Encoding.ASCII.GetBytes("year,figure\r\n2026,14");

    [TestMethod]
    [Requirement("FR-PDF-403")]
    public void EmbedOleData_EmbedsAPayloadThatTwoSlidesShowOnce()
    {
        string text = Export(Options(), out PdfExportResult result);

        Assert.AreEqual(1, result.Statistics.EmbeddedFiles);
        Assert.AreEqual(1, Regex.Count(text, "/Type\\s*/EmbeddedFile\\b"));
        Assert.Contains("/EmbeddedFiles", text);
        Assert.Contains("(slide 1, ", text);
        Assert.Contains("/UF(figures.csv)", text);
        Assert.Contains("/Subtype/text#2Fcsv", text);

        // PDF 1.7 has the files in the name tree only.
        Assert.DoesNotContain("/AF[", text);
        Assert.DoesNotContain("/AF [", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-403")]
    public void EmbedOleData_Pdf20_ListsTheFileOnTheCatalogAndOnBothPages()
    {
        string text = Export(Options() with { Compliance = PdfCompliance.Pdf20 }, out _);

        Assert.AreEqual(3, Regex.Count(text, "/AF\\s*\\["));
        Assert.Contains("/AFRelationship/Data", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-295")]
    public void EmbedOleData_PdfA3_AssociatesTheFile()
    {
        string text = Export(Options() with { Compliance = PdfCompliance.Parse("pdfa-3b") }, out PdfExportResult result);

        Assert.AreEqual(1, result.Statistics.EmbeddedFiles);
        Assert.AreEqual(3, Regex.Count(text, "/AF\\s*\\["));
    }

    [TestMethod]
    [Requirement("FR-PDF-296")]
    public void EmbedOleData_PdfA2_IsIgnored()
    {
        _ = Export(Options() with { Compliance = PdfCompliance.Parse("pdfa-2b") }, out PdfExportResult result);

        Assert.AreEqual(0, result.Statistics.EmbeddedFiles);
    }

    [TestMethod]
    public void WithoutTheOption_NothingIsEmbedded()
    {
        string text = Export(TestDeck.Plain, out PdfExportResult result);

        Assert.AreEqual(0, result.Statistics.EmbeddedFiles);
        Assert.DoesNotContain("/EmbeddedFile", text);
    }

    [TestMethod]
    public void EmbedOleData_Handout_ListsTheFilesOfTheSlidesOfThePage()
    {
        _ = Export(Options() with { Layout = new HandoutPageLayout() }, out PdfExportResult result);

        Assert.AreEqual(1, result.Statistics.EmbeddedFiles);
    }

    internal static Presentation OleDeck()
    {
        Presentation deck = TestDeck.Create(2);
        var box = new Rect2D(Length.FromPoints(40), Length.FromPoints(60), Length.FromPoints(200), Length.FromPoints(100));
        foreach (Slide slide in deck.Slides)
        {
            _ = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(s_figures, "figures.csv", "Package"), box);
        }

        return deck;
    }

    private static PdfExportOptions Options()
    {
        return TestDeck.Plain with { Attachments = new PdfAttachmentOptions { EmbedOleData = true } };
    }

    private static string Export(PdfExportOptions options, out PdfExportResult result)
    {
        using Presentation deck = OleDeck();
        using var output = new MemoryStream();
        result = deck.SaveAsPdf(output, options);
        return TestDeck.ExportedPdfText(output.ToArray());
    }
}
