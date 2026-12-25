// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Metadata;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>T27.17.04: PDF/UA-2 and the levels of Well-Tagged PDF as files.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfUa2ProfileTests
{
    private const string Accessibility = "http://pdfa.org/declarations/wtpdf#accessibility1.0";
    private const string Reuse = "http://pdfa.org/declarations/wtpdf#reuse1.0";
    private static readonly XNamespace s_ua = "http://www.aiim.org/pdfua/ns/id/";
    private static readonly XNamespace s_declaration = "http://pdfa.org/declarations/";

    [TestMethod]
    [DataRow("pdfua-2", "")]
    [DataRow("pdfua-2+wtpdf-accessibility", Accessibility)]
    [DataRow("pdfua-2+wtpdf-reuse", Reuse)]
    [DataRow("pdfua-2+wtpdf-accessibility+wtpdf-reuse", Accessibility + " " + Reuse)]
    [DataRow("pdfa-4+pdfua-2", "")]
    [Requirement("FR-PDF-342")]
    [Requirement("FR-PDF-343")]
    public void File_IsTaggedPdf20WithItsIdentification(string compliance, string declarations)
    {
        using Presentation deck = Deck();
        PdfExportOptions options = TestDeck.Plain with
        {
            Compliance = PdfCompliance.Parse(compliance),
            Metadata = new PdfMetadataOptions { Title = "Title", Language = "en" },

            // The profile turns these on again.
            Accessibility = new PdfAccessibilityOptions { Tagged = false },
            Navigation = new PdfNavigationOptions { DisplayDocTitle = false },
        };

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, options);

        ReachabilityCheck.AssertAllReachable(file);
        Assert.StartsWith("%PDF-2.0", ExportedPdf.Latin1(file));
        Assert.AreEqual(PdfCompliance.Parse(compliance), result.Compliance);
        XElement xmp = MetadataFiles.Description(file);
        Assert.AreEqual("2", (string?)xmp.Element(s_ua + "part"));
        Assert.AreEqual("2024", (string?)xmp.Element(s_ua + "rev"));
        Assert.IsNotNull(xmp.Element(MetadataFiles.Dc + "title"));
        Assert.AreEqual(declarations, string.Join(' ', xmp.Elements(s_declaration + "declarations").Descendants(s_declaration + "conformsTo").Select(static item => item.Value)));

        string catalog = ExportedPdf.ObjectBody(file, 1);
        Assert.Contains("/StructTreeRoot ", catalog);
        Assert.Contains("/MarkInfo<</Marked true>>", catalog);
        Assert.Contains("/Lang(en)", catalog);
        Assert.Contains("/ViewerPreferences<</DisplayDocTitle true>>", catalog);
        Assert.Contains("(http://iso.org/pdf2/ssn)", ExportedPdf.Latin1(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-336")]
    public void AFigureWithoutAlternateText_FailsAsUnderPdfUa1()
    {
        using Presentation deck = Deck();
        _ = deck.Slides[0].Shapes.Shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.Ellipse, TestDeck.Box(100, 200, 20, 20));

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => TestDeck.Export(
            deck, TestDeck.Plain with { Compliance = PdfCompliance.Parse("pdfua-2"), Metadata = new PdfMetadataOptions { Title = "Title", Language = "en" } }));

        Assert.AreEqual("PS2728", exception.Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-PDF-343")]
    public void Declarations_AreThoseOfTheConformance()
    {
        Assert.IsEmpty(PdfUa2Profile.GetDeclarations(WtpdfConformance.None));
        Assert.HasCount(2, PdfUa2Profile.GetDeclarations(WtpdfConformance.AccessibilityAndReuse));
    }

    private static Presentation Deck()
    {
        var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddTextBox(TestDeck.Box(10, 10, 300, 40), "Text");
        return deck;
    }
}
