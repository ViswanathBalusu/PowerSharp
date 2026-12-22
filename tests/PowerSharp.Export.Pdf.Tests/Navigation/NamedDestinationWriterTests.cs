// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
namespace PowerSharp.Export.Pdf.Tests.Navigation;

[TestClass]
public sealed class NamedDestinationWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-239")]
    public void EverySlide_HasADestinationNamedByItsIdentifier()
    {
        using Presentation deck = TestDeck.Create(2);

        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Navigation = new PdfNavigationOptions { NamedDestinations = true } });

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/Names<</Dests ", text);
        foreach (Slide slide in deck.Slides)
        {
            Assert.Contains("(slide-" + slide.Id + ")", text);
        }
    }
}
