// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
namespace PowerSharp.Export.Pdf.Tests.Navigation;

[TestClass]
public sealed class SectionOutlineTests
{
    [TestMethod]
    [Requirement("FR-PDF-251")]
    [DataRow(true, "/Count 2/Dest")]
    [DataRow(false, "/Count -2/Dest")]
    public void Sections_AreParentsOfTheirExportedSlides_AndEmptyOnesAreLeftOut(bool open, string count)
    {
        using Presentation deck = TestDeck.Create(3);
        _ = deck.Sections.Add("Opening", deck.Slides[0]);
        _ = deck.Sections.Add("Closing", deck.Slides[2]);
        deck.Slides[2].Hidden = true;

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, TestDeck.Plain with { Navigation = new PdfNavigationOptions { OutlineOpen = open } });

        string text = TestDeck.ExportedPdfText(file);
        Assert.AreEqual(3, result.Statistics.OutlineItems);
        Assert.Contains("/Title(Opening)", text);
        Assert.DoesNotContain("/Title(Closing)", text);
        Assert.Contains(count, text);
    }
}
