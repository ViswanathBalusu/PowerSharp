// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Animation;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Profiles;
using PowerSharp.Export.Pdf.Tests.StructureTree;
using PowerSharp.Primitives;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Pdf.Tests.Layouts;

/// <summary>T27.19.06: a page for the state before the first click and one after each click.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-406")]
public sealed partial class BuildStepPagesTests
{
    private static readonly PdfExportOptions s_steps = TestDeck.Plain with
    {
        PagePerBuildStep = true,
        Metadata = new PdfMetadataOptions { Title = "Builds", Language = "en" },
    };

    private static readonly bool[] s_square = [false, false, true, false, false];
    private static readonly bool[] s_first = [false, true, false, false, false];
    private static readonly bool[] s_last = [false, false, false, true, false];

    // Three slides; on the second one a square comes with the first click and goes with the second, and a text comes with the second.
    private static Presentation Deck()
    {
        Presentation deck = TestDeck.Create(3);
        Slide slide = deck.Slides[1];
        foreach (Shape shape in deck.Slides.SelectMany(static one => one.Shapes.Shapes).Where(static shape => shape is not AutoShape { TextBody: { } body } || body.GetPlainText().Length == 0))
        {
            shape.AltText = "A bar";
        }

        AutoShape square = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(200, 200, 33, 33));
        square.AltText = "A square";
        AutoShape note = slide.Shapes.Shapes.AddTextBox(TestDeck.Box(200, 300, 300, 40), "Late text");
        AnimationSequence main = slide.GetOrCreateTiming().MainSequence;
        _ = main.AddEffect(square, EffectPresets.Resolve(EffectType.Appear), EffectTrigger.OnClick);
        _ = main.AddEffect(square, EffectPresets.Resolve(EffectType.Appear, effectClass: EffectClass.Exit), EffectTrigger.OnClick);
        _ = main.AddEffect(note, EffectPresets.Resolve(EffectType.Appear), EffectTrigger.WithPrevious);
        return deck;
    }

    // The rectangle that every slide of the deck has.
    private static AutoShape Bar(Slide slide)
    {
        return slide.Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.GetSlideBounds(BoundsKind.Frame).Height == Length.FromPoints(50));
    }

    private static string[] Contents(byte[] file)
    {
        return [.. ExportedPdf.ContentStreams(file)];
    }

    [TestMethod]
    public void EachClick_HasAPage_WithWhatIsSeenThen()
    {
        using Presentation deck = Deck();
        PdfExportOptions options = s_steps with { Accessibility = new PdfAccessibilityOptions { Tagged = false } };

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, options);

        Assert.AreEqual(5, TestDeck.CountPages(file));
        Assert.AreEqual(5, result.Summary.PageCount);
        string[] contents = Contents(file);
        bool[] squares = [.. contents.Select(static content => content.Contains("1 0 0 1 200 200 cm", StringComparison.Ordinal))];
        CollectionAssert.AreEqual(s_square, squares);
        Assert.IsEmpty(PdfExportTests.Of(result, "PS2702"));

        // Without the option the slide looks as declared.
        Assert.AreEqual(3, TestDeck.CountPages(TestDeck.Export(deck).File));
    }

    [TestMethod]
    public void TheStepsOfASlide_ShareItsLabelAndItsOutlineEntry()
    {
        using Presentation deck = Deck();

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, s_steps with { Navigation = new PdfNavigationOptions { NamedDestinations = true } });

        string text = TestDeck.ExportedPdfText(file);
        Assert.AreEqual(3, result.Statistics.OutlineItems);
        Assert.Contains("0<</S/D/St 1>>2<</S/D/St 2>>3<</S/D/St 2>>]", text);

        // The entry of the second slide leads to the second page, which is its first.
        int[] pages = PageObjects(file);
        int entry = text.IndexOf("/Title(Slide 2)/Parent ", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, entry);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"[{pages[1]} 0 R/"), text[entry..text.IndexOf("endobj", entry, StringComparison.Ordinal)]);
    }

    [TestMethod]
    public void OnlyTheLastStep_HasStructure()
    {
        using Presentation deck = Deck();

        (byte[] file, _) = TestDeck.Export(deck, s_steps);

        string[] contents = Contents(file);
        int[] marked = [.. contents.Select(static content => content.Split("/MCID ").Length - 1)];
        Assert.AreEqual(0, marked[1]);
        Assert.AreEqual(0, marked[2]);
        Assert.IsGreaterThan(0, marked[3]);
        Assert.IsGreaterThan(0, marked[0]);
        Assert.IsGreaterThan(0, marked[4]);

        // Everything of the pages before is in artifacts, and each sequence is closed.
        foreach (string content in contents)
        {
            Assert.AreEqual(content.Split("BDC\n").Length, content.Split("EMC\n").Length);
        }

        Assert.Contains("/Artifact", contents[1]);
        Assert.HasCount(3, TaggedPdf.Elements(file, "Sect"));
    }

    [TestMethod]
    public void PdfUa_CountsWhatTheLastStepShows()
    {
        using Presentation deck = Deck();
        _ = deck.Slides[1].GetOrCreateTiming().MainSequence.AddEffect(
            Bar(deck.Slides[1]), EffectPresets.Resolve(EffectType.Appear, effectClass: EffectClass.Exit), EffectTrigger.OnClick);

        (byte[] file, _) = TestDeck.Export(deck, s_steps with { Compliance = PdfCompliance.Parse("pdfa-2a+pdfua-1") });

        ProfileFile.AssertPdfUa1(file);
        ProfileFile.AssertPdfA(file, 2, "A");
        Assert.AreEqual(6, TestDeck.CountPages(file));
    }

    [TestMethod]
    [DataRow(true, 1)]
    [DataRow(false, 3)]
    public void Links_AreOnThePagesThatMayHaveThem(bool isTagged, int annotations)
    {
        using Presentation deck = Deck();
        Bar(deck.Slides[1]).ClickAction = Hyperlink.ToUrl("https://example.com/");

        (_, PdfExportResult result) = TestDeck.Export(deck, s_steps with { Accessibility = new PdfAccessibilityOptions { Tagged = isTagged } });

        // The ends of an annotation are tagged with its link, which the artifacts before the last step cannot have.
        Assert.AreEqual(annotations, result.Statistics.LinkAnnotations);
    }

    [TestMethod]
    public void ALinkToTheSlide_LeadsToItsFirstStep()
    {
        using Presentation deck = Deck();
        Bar(deck.Slides[2]).ClickAction = Hyperlink.ToSlide(deck.Slides[1]);

        byte[] file = TestDeck.Export(deck, s_steps with { Navigation = new PdfNavigationOptions { Outlines = PdfOutlineMode.None } }).File;

        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"[{PageObjects(file)[1]} 0 R/"), TestDeck.ExportedPdfText(file));
    }

    [TestMethod]
    public void TheTransition_IsOnTheFirstStep_AndTheAdvanceOnTheLast()
    {
        using Presentation deck = Deck();
        SlideTransition transition = deck.Slides[1].GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.AdvanceAfter = TimeSpan.FromSeconds(7);

        byte[] file = TestDeck.Export(deck, s_steps with { Navigation = new PdfNavigationOptions { PageTransitions = true } }).File;

        string[] pages = [.. PageObjects(file).Select(number => ExportedPdf.ObjectBody(file, number))];
        CollectionAssert.AreEqual(s_first, pages.Select(static page => page.Contains("/Trans", StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEqual(s_last, pages.Select(static page => page.Contains("/Dur 7", StringComparison.Ordinal)).ToArray());
    }

    [TestMethod]
    public void ASelection_TakesEverySlideOnce_AndNotesShowSlidesAtRest()
    {
        using Presentation deck = Deck();

        Assert.AreEqual(3, TestDeck.CountPages(TestDeck.Export(deck, s_steps with { Pages = ExportPageSelection.Parse("2") }).File));
        (byte[] notes, PdfExportResult result) = TestDeck.Export(deck, s_steps with { Layout = new NotesPageLayout() });
        Assert.AreEqual(3, TestDeck.CountPages(notes));
        Assert.AreEqual("PagePerBuildStep", PdfExportTests.Of(result, "PS2702").Single().Arguments.Single(static argument => argument.Key == "setting").Value);
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void TheFile_IsTheSame_WithPagesBuiltAhead()
    {
        using Presentation deck = Deck();
        PdfExportOptions one = s_steps with { Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 1 } };
        PdfExportOptions four = s_steps with { Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 4 } };

        CollectionAssert.AreEqual(TestDeck.Export(deck, one).File, TestDeck.Export(deck, four).File);
    }

    // The object numbers of the pages in their order; object 2 is the root of the page tree.
    private static int[] PageObjects(byte[] file)
    {
        string root = ExportedPdf.ObjectBody(file, 2);
        int kids = root.IndexOf("/Kids[", StringComparison.Ordinal) + 6;
        return [.. PageReferencePattern().Matches(root[kids..root.IndexOf(']', kids)]).Select(static match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))];
    }

    [GeneratedRegex("([0-9]+) 0 R", RegexOptions.CultureInvariant)]
    private static partial Regex PageReferencePattern();
}
