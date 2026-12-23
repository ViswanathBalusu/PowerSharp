// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>T27.16.06: the tags of notes pages and handouts.</summary>
[TestClass]
public sealed class LayoutPageTaggingTests
{
    [TestMethod]
    public void SaveAsPdf_NotesPagesOfPdf17_PutTheNotesInASectionTitledNotes()
    {
        byte[] file = Export(new NotesPageLayout(), PdfCompliance.PdfUa1);

        // The second slide has no notes, so its page has its figure alone.
        Assert.AreEqual("Document(Sect(Figure[0] Sect(P[1] P[2])) Sect(Figure[0]))", TaggedPdf.Tree(file));
        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/T(Notes)", text);
        Assert.Contains("/Alt(Slide 1)", text);
    }

    [TestMethod]
    public void SaveAsPdf_NotesPagesOfPdf20_PutTheNotesInAnAside()
    {
        byte[] file = Export(new NotesPageLayout(), PdfCompliance.Pdf20);

        Assert.AreEqual("Document(Sect(Figure[0] Aside(P[1] P[2])) Sect(Figure[0]))", TaggedPdf.Tree(file));
    }

    [TestMethod]
    public void SaveAsPdf_NotesWithoutTagNotesAsAside_AreNotGathered()
    {
        byte[] file = Export(new NotesPageLayout(), PdfCompliance.PdfUa1, gather: false);

        Assert.AreEqual("Document(Sect(Figure[0] P[1] P[2]) Sect(Figure[0]))", TaggedPdf.Tree(file));
    }

    [TestMethod]
    public void SaveAsPdf_Handout_TagsEverySlideAsAFigureAndTheRestAsArtifacts()
    {
        byte[] file = Export(new HandoutPageLayout { Kind = HandoutKind.Two, PrintSlideNumbers = true }, PdfCompliance.PdfUa1);

        Assert.AreEqual("Document(Sect(Figure[0] Figure[1]))", TaggedPdf.Tree(file));
        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/Alt(Slide 2)", text);
        Assert.Contains("/Artifact", text);
    }

    private static byte[] Export(PageLayoutOptions layout, PdfCompliance compliance, bool gather = true)
    {
        using Presentation deck = TestDeck.Create(2);
        deck.Slides[0].EnsureNotes().Text = "First\nSecond";
        PdfExportOptions options = TestDeck.Plain with
        {
            Layout = layout,
            Compliance = compliance,
            Metadata = new PdfMetadataOptions { Title = "Title", Language = "en-US" },
            Accessibility = new PdfAccessibilityOptions { TagNotesAsAside = gather },
        };
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, options);
        return output.ToArray();
    }
}
