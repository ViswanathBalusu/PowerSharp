// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
namespace PowerSharp.Export.Pdf.Tests.Navigation;

[TestClass]
public sealed class ViewerSettingsWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-254")]
    [Requirement("FR-PDF-255")]
    [Requirement("FR-PDF-263")]
    public void SlideExport_OpensOneWholeSlide_AndShowsTheTitle()
    {
        using Presentation deck = TestDeck.Create(1);

        (byte[] file, _) = TestDeck.Export(deck);

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/PageLayout/SinglePage/OpenAction[", text);
        Assert.Contains("/ViewerPreferences<</DisplayDocTitle true>>", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-254")]
    public void WithoutAnOutline_AutoWritesNoPageMode()
    {
        using Presentation deck = TestDeck.Create(1);

        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Navigation = new PdfNavigationOptions { Outlines = PdfOutlineMode.None } });

        string text = TestDeck.ExportedPdfText(file);
        Assert.DoesNotContain("/PageMode", text);
        Assert.DoesNotContain("/Outlines", text);
    }
}
