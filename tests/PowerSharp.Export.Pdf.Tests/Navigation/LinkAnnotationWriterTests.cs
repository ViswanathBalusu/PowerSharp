// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
namespace PowerSharp.Export.Pdf.Tests.Navigation;

[TestClass]
public sealed class LinkAnnotationWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-230")]
    public void ShapeLink_IsAnAnnotationOverItsBox_WithoutBorderOrAppearance()
    {
        using Presentation deck = TestDeck.Create(1);
        Shape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(50, 60, 100, 40));
        shape.ClickAction = Hyperlink.ToUrl("https://example.com/");
        float height = (float)(deck.SlideSize.Height.Emu / 12700.0);

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck);

        string text = TestDeck.ExportedPdfText(file);
        Assert.AreEqual(1, result.Statistics.LinkAnnotations);
        Assert.Contains("/Annots[", text);
        Assert.Contains("/Type/Annot/Subtype/Link/Rect[50 " + (height - 100) + " 150 " + (height - 60) + "]/Border[0 0 0]/F 4/A<</S/URI/URI(https://example.com/)>>/Contents(https://example.com/)/StructParent 1>>", text);
        Assert.DoesNotContain("/AP", text);
        Assert.DoesNotContain("/QuadPoints", text);
        ReachabilityCheck.AssertAllReachable(file);
    }

    [TestMethod]
    [Requirement("FR-PDF-230")]
    public void LinkOfALayoutShape_IsOnEverySlideThatShowsIt()
    {
        using Presentation deck = TestDeck.Create(2);
        Shape shape = deck.Layouts[^1].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(400, 300, 100, 40));
        shape.ClickAction = Hyperlink.ToUrl("https://example.com/layout");

        (_, PdfExportResult result) = TestDeck.Export(deck);

        Assert.AreEqual(2, result.Statistics.LinkAnnotations);
    }

    [TestMethod]
    [Requirement("FR-PDF-236")]
    public void ShapeWithoutArea_IsDropped()
    {
        using Presentation deck = TestDeck.Create(1);
        Shape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(50, 60, 100, 0));
        shape.ClickAction = Hyperlink.ToUrl("https://example.com/");

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck);

        Assert.AreEqual(0, result.Statistics.LinkAnnotations);
        Assert.DoesNotContain("/Annots", TestDeck.ExportedPdfText(file));
        Assert.IsTrue(result.Summary.Diagnostics.Any(static d => d.Code.ToString() == "PS2723"));
    }

    [TestMethod]
    [Requirement("FR-PDF-231")]
    [Requirement("FR-PDF-233")]
    public void ProgramsMacrosAndEndShow_AreNeverActions()
    {
        using Presentation deck = TestDeck.Create(1);
        foreach (Hyperlink link in new[] { Hyperlink.RunProgram("calc.exe"), Hyperlink.RunMacro("Macro1"), Hyperlink.EndShow })
        {
            deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(50, 60, 100, 40)).ClickAction = link;
        }

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck);

        string text = TestDeck.ExportedPdfText(file);
        Assert.AreEqual(0, result.Statistics.LinkAnnotations);
        Assert.DoesNotContain("/Launch", text);
        Assert.DoesNotContain("/JavaScript", text);
        Assert.DoesNotContain("calc.exe", text);
        Assert.IsTrue(result.Summary.Diagnostics.Any(static d => d.Code.ToString() == "PS2720"));
        Assert.IsTrue(result.Summary.Diagnostics.Any(static d => d.Code.ToString() == "PS2722"));
    }

    [TestMethod]
    [Requirement("FR-PDF-230")]
    public void TextLink_IsAnAnnotationPerLine()
    {
        using Presentation deck = TestDeck.Create(1);
        AutoShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(TestDeck.Box(10, 200, 300, 40), "linked words");
        box.TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/text");

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck);

        Assert.AreEqual(1, result.Statistics.LinkAnnotations);
        Assert.HasCount(1, Regex.Matches(TestDeck.ExportedPdfText(file), Regex.Escape("(https://example.com/text)")));
    }
}
