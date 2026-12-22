// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Pdf.Tests;

/// <summary>T27.03.05: the pages, their order and their size.</summary>
[TestClass]
public sealed partial class PdfPageSourceTests
{
    private static readonly DiagnosticsReporter s_reporter = new(new CollectingDiagnosticsSink());

    [TestMethod]
    public void HiddenSlides_AreLeftOutUnlessIncluded()
    {
        using Presentation deck = TestDeck.Create(4);
        deck.Slides[1].Hidden = true;

        // The rectangle of slide n is n points wide, which tells the pages apart.
        Assert.AreEqual("1, 3, 4", SlidesOf(deck, ExportPageSelection.All));
        Assert.AreEqual("1, 2, 3, 4", SlidesOf(deck, ExportPageSelection.All with { IncludeHidden = true }));
        Assert.AreEqual(
            "1, 2, 3, 4",
            SlidesOf(TestDeck.Export(deck, TestDeck.Plain with { Rendering = new RenderOptions { IncludeHiddenSlides = true } }).File));
    }

    [TestMethod]
    public void Pages_FollowTheOrderOfTheSelection()
    {
        using Presentation deck = TestDeck.Create(5);
        Assert.AreEqual("5, 1, 2", SlidesOf(deck, ExportPageSelection.Parse("5,1-2")));
    }

    [TestMethod]
    public void NoPage_FailsBeforeTheFirstByte()
    {
        using Presentation hidden = TestDeck.Create(1);
        hidden.Slides[0].Hidden = true;
        using Presentation empty = TestDeck.Create(0);
        foreach (Presentation deck in (Presentation[])[hidden, empty])
        {
            using var output = new MemoryStream();
            PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => deck.SaveAsPdf(output));
            Assert.AreEqual("PS2704", exception.Code.ToString());
            Assert.AreEqual(0, output.Length);
        }
    }

    [TestMethod]
    public void ASlideThatDoesNotExist_IsAnArgumentError()
    {
        using Presentation deck = TestDeck.Create(2);
        using var output = new MemoryStream();
        _ = Assert.Throws<ArgumentException>(() => deck.SaveAsPdf(output, new PdfExportOptions { Pages = ExportPageSelection.FromPositions(3) }));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void PageSize_IsThatOfTheSlide()
    {
        using Presentation deck = TestDeck.Create(1);
        deck.SetSlideSize(new SlideSize(Length.FromPoints(400), Length.FromPoints(300)), SlideSizeScaling.DoNotScale);
        string text = TestDeck.ExportedPdfText(TestDeck.Export(deck).File);
        Assert.Contains("/MediaBox[0 0 400 300]", text);
        Assert.DoesNotContain("/UserUnit", text);
        Assert.DoesNotContain("/CropBox", text);
    }

    [TestMethod]
    public void HandoutPages_HaveTheSizeOfTheHandout()
    {
        using Presentation deck = TestDeck.Create(3);
        (byte[] file, PdfExportResult result) = TestDeck.Export(
            deck,
            TestDeck.Plain with { Layout = new HandoutPageLayout { PageSize = new Size2D(Length.FromPoints(500), Length.FromPoints(700)) } });
        Assert.AreEqual(1, result.Summary.PageCount);
        Assert.Contains("/MediaBox[0 0 500 700]", TestDeck.ExportedPdfText(file));
    }

    [TestMethod]
    public void NotesPages_HaveTheSizeOfTheNotesPage()
    {
        // 6858000 x 9144000 EMU.
        using Presentation deck = TestDeck.Create(2);
        deck.Slides[0].EnsureNotes().Text = "Spoken";
        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Layout = new NotesPageLayout() });

        Assert.HasCount(2, ExportedPdf.ContentStreams(file));
        Assert.AreEqual(3, TestDeck.ExportedPdfText(file).Split("/MediaBox[0 0 540 720]").Length);
    }

    [TestMethod]
    public void NotesPages_WithComments_AreWider()
    {
        using Presentation deck = TestDeck.Create(1);
        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Layout = new NotesPageLayout { Comments = CommentsPlacement.Right } });

        Assert.Contains("/MediaBox[0 0 720 720]", TestDeck.ExportedPdfText(file));
    }

    [TestMethod]
    public void Background_IsAnArtifact()
    {
        string content = ExportedPdf.ContentStreams(Write(Page(200, 100), PdfCompliance.Pdf17)).Single();
        Assert.StartsWith("1 0 0 -1 0 100 cm\n/Artifact <</Type/Background/BBox[0 0 200 100]>> BDC\n", content);
        Assert.Contains("0 0 200 100 re\nf\nEMC\n", content);
    }

    [TestMethod]
    public void SlideFrame_IsDrawnOnSlidePagesOnly()
    {
        using Presentation deck = TestDeck.Create(1);
        PdfExportOptions framed = TestDeck.Plain with { SlideFrame = new SlideFrameStyle(new ColorF(1f, 0f, 0f, 1f), 3f) };
        Assert.Contains("1 0 0 RG", ExportedPdf.ContentStreams(TestDeck.Export(deck, framed).File).Single());
        Assert.DoesNotContain("1 0 0 RG", ExportedPdf.ContentStreams(TestDeck.Export(deck, framed with { Layout = new HandoutPageLayout() }).File).Single());
    }

    // The unit is the smallest whole number that brings the longest side to at most 14,400, or the largest power of a half that brings the
    // shortest side to at least 3.
    [TestMethod]
    [DataRow(3.0, 3.0, 1.0)]
    [DataRow(14400.0, 14400.0, 1.0)]
    [DataRow(20000.0, 10000.0, 2.0)]
    [DataRow(28801.0, 10000.0, 3.0)]
    [DataRow(2.0, 100.0, 0.5)]
    [DataRow(1.0, 1.0, 0.25)]
    [DataRow(20000.0, 5.0, 0.0)]
    [DataRow(1.0, 14400.0, 0.0)]
    public void UserUnit_BringsBothSidesIntoTheRange(double width, double height, double expected)
    {
        Assert.AreEqual(expected, PdfPageSource.GetUserUnit(width, height));
    }

    [TestMethod]
    [DataRow("pdf-1.6")]
    [DataRow("pdf-1.7")]
    [DataRow("pdf-2.0")]
    [DataRow("pdfa-2b")]
    public void LargePage_HasAUserUnitFromPdf16On(string compliance)
    {
        var parsed = PdfCompliance.Parse(compliance);
        PdfSourcePage page = PdfPageSource.Fit(Page(20000, 10000), parsed, 0, s_reporter, null);
        Assert.AreEqual(2.0, page.UserUnit);
        byte[] file = Write(page.DisplayList, parsed, page.UserUnit);
        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/MediaBox[0 0 10000 5000]/UserUnit 2", text);
        ReachabilityAssert(file);

        // The square from (100, 100) with a side of 200 points is drawn at half the size.
        Assert.Contains("0.5 0 0 0.5 0 0 cm", ExportedPdf.ContentStreams(file).Single());
    }

    [TestMethod]
    [DataRow("pdf-1.4", 20000f)]
    [DataRow("pdf-1.5", 20000f)]
    [DataRow("pdfa-1b", 20000f)]
    [DataRow("pdf-1.5", 2f)]
    public void PageOutsideTheRange_IsRefusedBeforePdf16(string compliance, float side)
    {
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(
            () => PdfPageSource.Fit(Page(side, side), PdfCompliance.Parse(compliance), 0, s_reporter, null));
        Assert.AreEqual("PS2703", exception.Code.ToString());
    }

    [TestMethod]
    [DataRow("pdf-1.4")]
    [DataRow("pdfa-1b")]
    [DataRow("pdf-2.0")]
    public void PageOf3Points_IsWrittenAsItIs(string compliance)
    {
        DisplayList page = Page(3, 3);
        PdfSourcePage result = PdfPageSource.Fit(page, PdfCompliance.Parse(compliance), 0, s_reporter, null);
        Assert.AreSame(page, result.DisplayList);
        Assert.AreEqual(1.0, result.UserUnit);
    }

    [TestMethod]
    public void SidesThatNoUnitFits_AreRefused()
    {
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => PdfPageSource.Fit(Page(20000, 5), PdfCompliance.Pdf17, 6, s_reporter, null));
        Assert.AreEqual("PS2703", exception.Code.ToString());
        Assert.Contains("Page 7", exception.Message);
    }

    private static DisplayList Page(float width, float height)
    {
        var builder = new DisplayListBuilder(new SizeF(width, height), background: new ColorF(1f, 1f, 1f, 1f));
        PathId square = builder.AddPath(new PathBuilder()
            .MoveTo(new Vector2(100, 100)).LineTo(new Vector2(300, 100)).LineTo(new Vector2(300, 300)).LineTo(new Vector2(100, 300)).Close().ToPath());
        builder.FillPath(square, builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f))));
        return builder.Build();
    }

    private static byte[] Write(DisplayList page, PdfCompliance compliance, double userUnit = 1)
    {
        (int major, int minor) = PowerSharp.Export.Pdf.Profiles.PdfProfileResolver.GetNumbers(compliance.Version);
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output, ExportedPdf.PlainClassic with { MajorVersion = major, MinorVersion = minor }))
        {
            writer.BeginDocument(DocumentInfo.Default);
            writer.RenderScaledPage(page, userUnit, CancellationToken.None);
            writer.EndDocument();
        }

        return output.ToArray();
    }

    private static void ReachabilityAssert(byte[] file)
    {
        PowerSharp.Export.Pdf.Writer.ReachabilityCheck.AssertAllReachable(file);
    }

    private static string SlidesOf(Presentation deck, ExportPageSelection pages)
    {
        return SlidesOf(TestDeck.Export(deck, TestDeck.Plain with { Pages = pages }).File);
    }

    private static string SlidesOf(byte[] file)
    {
        var slides = new List<string>();
        foreach (string content in ExportedPdf.ContentStreams(file))
        {
            slides.Add(RectanglePattern().Match(content).Groups[1].Value);
        }

        return string.Join(", ", slides);
    }

    [GeneratedRegex(@"(\d+) 50 re")]
    private static partial Regex RectanglePattern();
}
