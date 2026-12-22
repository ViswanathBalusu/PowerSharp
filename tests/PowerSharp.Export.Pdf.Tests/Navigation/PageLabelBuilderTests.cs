// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Rendering;
using PowerSharp.Testing;
namespace PowerSharp.Export.Pdf.Tests.Navigation;

[TestClass]
public sealed class PageLabelBuilderTests
{
    [TestMethod]
    [Requirement("FR-PDF-260")]
    [Requirement("FR-PDF-262")]
    public void Ranges_StartAtEachGap_AndAreOmittedWhenLabelsArePositions()
    {
        Assert.IsEmpty(PageLabelBuilder.Ranges([1, 2, 3], null));
        Assert.AreEqual("0:5 2:9", string.Join(' ', PageLabelBuilder.Ranges([5, 6, 9, 10], null).Select(static r => r.FirstPage + ":" + r.Start)));
    }

    [TestMethod]
    [Requirement("FR-PDF-261")]
    public void Ranges_WithAPrefix_AreKept()
    {
        Assert.AreEqual(new PageLabelRange(0, 1, "Handout "), PageLabelBuilder.Ranges([1, 2], "Handout ").Single());
    }

    [TestMethod]
    [Requirement("FR-PDF-260")]
    public void Export_LabelsPagesWithSlideNumbers()
    {
        using Presentation deck = TestDeck.Create(3);
        deck.FirstSlideNumber = 10;

        (byte[] file, _) = TestDeck.Export(deck);

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/PageLabels ", text);
        Assert.Contains("<</S/D/St 10>>", text);
    }

    /// <summary>Long notes take several pages of a slide.</summary>
    [TestMethod]
    [Requirement("FR-PDF-260")]
    public void FurtherNotesPages_HaveTheNumberOfTheirSlide()
    {
        using Presentation deck = TestDeck.Create(3);
        deck.Slides[1].EnsureNotes().Text = string.Join('\n', System.Linq.Enumerable.Repeat("Long", 200));

        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Layout = new NotesPageLayout() });

        string text = TestDeck.ExportedPdfText(file);
        Assert.IsGreaterThan(3, TestDeck.CountPages(file));
        Assert.Contains("0<</S/D/St 1>>2<</S/D/St 2>>", text);
    }
}
