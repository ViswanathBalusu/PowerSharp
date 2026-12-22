// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Testing;
namespace PowerSharp.Export.Pdf.Tests.Navigation;

[TestClass]
public sealed class OutlineBuilderTests
{
    [TestMethod]
    [Requirement("FR-PDF-250")]
    public void Title_IsFoldedTrimmedAndLimited_OrTheFallback()
    {
        Assert.AreEqual("a b c", OutlineBuilder.Title("  a\r\nb\tc\v ", 4, "Slide {0}"));
        Assert.AreEqual("Slide 4", OutlineBuilder.Title(" \n ", 4, "Slide {0}"));
        Assert.AreEqual("{1} {", OutlineBuilder.Title(null, 4, "{1} {"));
        Assert.AreEqual(254, OutlineBuilder.Title(new string('x', 254) + "\ud83d\ude00", 1, "{0}").Length);
    }

    [TestMethod]
    [Requirement("FR-PDF-252")]
    [Requirement("FR-PDF-254")]
    public void Export_HasOneLinkedItemPerSlide()
    {
        using Presentation deck = TestDeck.Create(3);

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck);

        string text = TestDeck.ExportedPdfText(file);
        Assert.AreEqual(3, result.Statistics.OutlineItems);
        Assert.Contains("/Type/Outlines/First ", text);
        Assert.Contains("/Count 3>>", text);
        Assert.Contains("/Title(Slide 2)/Parent ", text);
        Assert.Contains("/PageMode/UseOutlines", text);
    }
}
