// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Metadata;
using PowerSharp.Export.Pdf.Tests.StructureTree;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>T27.16.05: PDF/UA-1, what it asks of a deck and what names it in the file.</summary>
[TestClass]
public sealed class PdfUaProfileTests
{
    [TestMethod]
    [Requirement("FR-PDF-341")]
    [DataRow("pdfua-1", 0, null)]
    [DataRow("pdfa-2a+pdfua-1", 2, "A")]
    [DataRow("pdfa-3a+pdfua-1", 3, "A")]
    public void AFileWithTitleAndDescriptions_IsWritten(string compliance, int part, string? conformance)
    {
        using Presentation deck = Deck();
        (byte[] file, _) = TestDeck.Export(deck, Options(compliance));

        Assert.StartsWith("%PDF-1.7", TestDeck.ExportedPdfText(file));
        ProfileFile.AssertPdfUa1(file);
        XElement? schemas = MetadataFiles.Description(file).Element(MetadataFiles.PdfaExtension + "schemas");
        if (conformance is null)
        {
            Assert.IsNull(schemas);
            return;
        }

        // ISO 19005 allows only properties of schemas that it knows or that the packet declares.
        ProfileFile.AssertPdfA(file, part, conformance);
        XElement declared = schemas!.Descendants(MetadataFiles.PdfaSchema + "prefix").Single(static prefix => prefix.Value == "pdfuaid").Parent!;
        Assert.AreEqual("part", declared.Descendants(MetadataFiles.PdfaProperty + "name").Single().Value);
        Assert.AreEqual("Integer", declared.Descendants(MetadataFiles.PdfaProperty + "valueType").Single().Value);
        Assert.AreEqual("internal", declared.Descendants(MetadataFiles.PdfaProperty + "category").Single().Value);
    }

    [TestMethod]
    [Requirement("FR-PDF-341")]
    public void WithoutAnyTitle_ItFails()
    {
        using Presentation deck = Deck();
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(
            () => TestDeck.Export(deck, Options("pdfua-1") with { Metadata = new PdfMetadataOptions { Title = " ", Language = "en" } }));
        Assert.AreEqual("PS2701", exception.Code.ToString());
        Assert.Contains("title", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-336")]
    public void AFigureWithoutAlternateText_FailsWithPs2728()
    {
        using Presentation deck = Deck();
        _ = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, TestDeck.Box(100, 200, 20, 20));

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => TestDeck.Export(deck, Options("pdfua-1")));

        Assert.AreEqual("PS2728", exception.Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-PDF-336")]
    public void CheckTree_ListsEveryFigureAndFormulaWithoutText()
    {
        List<PdfStructureElement> tree = Tree(static builder =>
        {
            Add(builder, new StructureTag(StructureRole.Figure));
            Add(builder, new StructureTag(StructureRole.Figure, "A chart"));
            Add(builder, new StructureTag(StructureRole.Formula, "  "));
        });

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => PdfUaProfile.CheckTree(tree, [7], checkHeadings: false, null));

        Assert.AreEqual("PS2728", exception.Code.ToString());
        Assert.Contains("a Figure on slide 7, a Formula on slide 7.", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-339")]
    [DataRow("H1 H2 H3 H2 H1", null)]
    [DataRow("H1 H1 H2 H3 H1 H2", null)]
    [DataRow("P", null)]
    [DataRow("H2", "level 2 as the first one")]
    [DataRow("H1 H3", "level 3 after one of level 1")]
    [DataRow("H1 H2 H1 H3", "level 3 after one of level 1")]
    public void CheckTree_HeadingsNeverSkipALevel(string roles, string? message)
    {
        List<PdfStructureElement> tree = Tree(builder =>
        {
            foreach (string role in roles.Split(' '))
            {
                Add(builder, new StructureTag(Enum.Parse<StructureRole>(role)));
            }
        });

        // PDF/A level a has no such rule.
        PdfUaProfile.CheckTree(tree, [3], checkHeadings: false, null);
        if (message is null)
        {
            PdfUaProfile.CheckTree(tree, [3], checkHeadings: true, null);
            return;
        }

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => PdfUaProfile.CheckTree(tree, [3], checkHeadings: true, null));
        Assert.AreEqual("PS2729", exception.Code.ToString());
        Assert.Contains("Slide 3", exception.Message);
        Assert.Contains(message, exception.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-369")]
    public void PdfUa_WithEncryption_LetsAssistiveTechnologyRead()
    {
        using Presentation deck = Deck();
        using var password = PowerSharp.Security.SecretValue.FromChars("owner-word");
        (byte[] file, _) = TestDeck.Export(
            deck, Options("pdfua-1") with { Encryption = new PdfEncryptionOptions { OwnerPassword = password, Permissions = PdfPermissions.None } });

        // ISO 32000-1 Table 22: bit 10 (value 512) of /P.
        string text = TestDeck.ExportedPdfText(file);
        int start = text.IndexOf("/P -", StringComparison.Ordinal) + 3;
        int value = int.Parse(text[start..text.IndexOfAny(['/', '>'], start)], System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual(512, value & 512);
    }

    private static PdfExportOptions Options(string compliance)
    {
        return TestDeck.Plain with { Compliance = PdfCompliance.Parse(compliance), Metadata = new PdfMetadataOptions { Title = "The deck", Language = "en" } };
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddTextBox(TestDeck.Box(10, 10, 300, 40), "Text");
        slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(100, 100, 20, 20)).AltText = "A square";
        return presentation;
    }

    private static void Add(DisplayListBuilder builder, StructureTag tag)
    {
        TaggedPdf.Tag(builder, tag, () => TaggedPdf.Rect(builder, 0));
    }

    private static List<PdfStructureElement> Tree(Action<DisplayListBuilder> draw)
    {
        using var output = new System.IO.MemoryStream();
        using var writer = new PdfDocumentWriter(output, TaggedPdf.Settings);
        writer.BeginDocument(DocumentInfo.Default);
        writer.RenderPage(TaggedPdf.Page(draw), default);
        return [.. writer.Structure!.GetElements()];
    }
}
