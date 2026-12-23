// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>T27.15.01: the levels that are written, what names them in the file, and the levels that are refused.</summary>
[TestClass]
public sealed class PdfAProfileTests
{
    private static readonly PdfExportOptions s_options = TestDeck.Plain with { Metadata = new PdfMetadataOptions { Language = "en" } };

    [TestMethod]
    [Requirement("FR-PDF-290")]
    [DataRow("pdfa-1a", 1, "A")]
    [DataRow("pdfa-1b", 1, "B")]
    [DataRow("pdfa-2a", 2, "A")]
    [DataRow("pdfa-2b", 2, "B")]
    [DataRow("pdfa-2u", 2, "U")]
    [DataRow("pdfa-3a", 3, "A")]
    [DataRow("pdfa-3b", 3, "B")]
    [DataRow("pdfa-3u", 3, "U")]
    public void EachLevelOfTheFirstThreeParts_IsWrittenAsItsPartAsks(string compliance, int part, string conformance)
    {
        using Presentation deck = TextDeck();
        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, s_options with { Compliance = PdfCompliance.Parse(compliance) });

        ProfileFile.AssertPdfA(file, part, conformance);
        Assert.AreEqual(compliance, result.Compliance.ToString());
    }

    [TestMethod]
    [Requirement("FR-PDF-293")]
    [DataRow(PdfAPart.A1a, 1, "A", 0)]
    [DataRow(PdfAPart.A2u, 2, "U", 0)]
    [DataRow(PdfAPart.A3b, 3, "B", 0)]
    [DataRow(PdfAPart.A4, 4, null, 2020)]
    [DataRow(PdfAPart.A4f, 4, "F", 2020)]
    [DataRow(PdfAPart.A4e, 4, "E", 2020)]
    public void GetIdentification_NamesPartLevelAndRevision(PdfAPart level, int part, string? conformance, int revision)
    {
        XmpIdentification identification = PdfAProfile.GetIdentification(new PdfCompliance { PdfA = level })!;

        Assert.AreEqual(part, identification.PdfAPart);
        Assert.AreEqual(conformance, identification.PdfAConformance);
        Assert.AreEqual(revision, identification.PdfARevision);
        Assert.AreEqual(0, identification.PdfUaPart);
    }

    [TestMethod]
    [Requirement("FR-PDF-290")]
    public void GetIdentification_WithoutAStandard_IsNull()
    {
        Assert.IsNull(PdfAProfile.GetIdentification(PdfCompliance.Pdf17));
    }

    [TestMethod]
    [Requirement("FR-PDF-305")]
    [DataRow("notes")]
    [DataRow("handout")]
    public void LevelA_OfPagesWithComments_IsRefusedBeforeTheFirstByte(string kind)
    {
        using Presentation deck = TextDeck();
        using var output = new MemoryStream();
        PdfExportOptions options = s_options with
        {
            Compliance = PdfCompliance.Parse("pdfa-2a"),
            Layout = kind == "notes" ? new NotesPageLayout { Comments = CommentsPlacement.Bottom } : new HandoutPageLayout { IncludeCommentPages = true },
        };

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => deck.SaveAsPdf(output, options));

        Assert.AreEqual("PS2701", exception.Code.ToString());
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    [Requirement("FR-PDF-336")]
    public void LevelA_WithAShapeWithoutADescription_FailsWithItsReference()
    {
        using Presentation deck = TextDeck();
        _ = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(100, 100, 20, 20));

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(
            () => TestDeck.Export(deck, s_options with { Compliance = PdfCompliance.Parse("pdfa-2a") }));

        Assert.AreEqual("PS2728", exception.Code.ToString());

        // Level b says nothing about the structure.
        ProfileFile.AssertPdfA(TestDeck.Export(deck, s_options with { Compliance = PdfCompliance.Parse("pdfa-2b") }).File, 2, "B");
    }

    [TestMethod]
    [Requirement("FR-PDF-305")]
    public void CheckSlide_WhenTheTreeSaysLessThanTheShapes_NamesTheSlide()
    {
        using Presentation deck = TextDeck();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(TestDeck.Box(10, 10, 300, 100), "One");
        var compliance = PdfCompliance.Parse("pdfa-2a");
        PdfUaProfile.CheckSlide([Element(StructureRole.P)], slide, compliance, null);
        Assert.Contains("slide 2", Assert.ThrowsExactly<PdfExportException>(() => PdfUaProfile.CheckSlide([], slide, compliance, null)).Message);

        box.TextBody!.Paragraphs[0].Properties.Bullet = new PowerSharp.RichText.Bullet.Character("-");
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => PdfUaProfile.CheckSlide([Element(StructureRole.P)], slide, compliance, null));
        Assert.AreEqual("PS2701", exception.Code.ToString());
        Assert.Contains("its bullets are not a list", exception.Message);
        PdfUaProfile.CheckSlide([Element(StructureRole.L), Element(StructureRole.LBody)], slide, compliance, null);

        // The exporter does make a list of it.
        ProfileFile.AssertPdfA(TestDeck.Export(deck, s_options with { Compliance = compliance }).File, 2, "A");
    }
    [TestMethod]
    [Requirement("FR-PDF-043")]
    public void ATitleBeyondTheLimitOfTheProfile_IsCutInBothPlaces()
    {
        using Presentation deck = TextDeck();
        var sink = new CollectingDiagnosticsSink();
        string title = new('t', 40_000);
        (byte[] file, _) = TestDeck.Export(
            deck,
            s_options with
            {
                Compliance = PdfCompliance.Parse("pdfa-2b"),
                Metadata = new PdfMetadataOptions { Title = title, Language = "en" },
                Runtime = new ExportRuntimeOptions { Diagnostics = sink },
            });

        // ISO 19005-2 section 6.1.13: at most 32,767 bytes.
        Assert.Contains("/Title(" + title[..32_767] + ")", TestDeck.ExportedPdfText(file));
        Assert.DoesNotContain(title[..32_768], TestDeck.ExportedPdfText(file));
        Assert.Contains(static diagnostic => diagnostic.Code.ToString() == "PS2706", sink.Diagnostics);
    }

    private static PdfStructureElement Element(StructureRole role)
    {
        return new PdfStructureElement(new StructureTag(role), parent: null, pageIndex: 0);
    }

    private static Presentation TextDeck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddTextBox(TestDeck.Box(10, 10, 300, 40), "Office affinity");
        return presentation;
    }
}
