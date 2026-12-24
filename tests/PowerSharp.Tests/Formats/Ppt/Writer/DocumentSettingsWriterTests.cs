// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="DocumentSettingsWriter"/> (T22.19.06, FR-PPT-335): headers and footers, comments, shows, tags, view settings, print settings and line break rules are read
/// back equal.
/// </summary>
[TestClass]
public sealed class DocumentSettingsWriterTests
{
    private static Presentation Create(int slides)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[1]);
        }

        return presentation;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Write_HeadersAndFooters_AreReadBack(bool roundTrip)
    {
        using Presentation presentation = Create(3);
        SlideHeaderFooter first = presentation.Slides[0].HeaderFooter;
        first.SetFooterVisible(true);
        first.FooterText = "Own footer";
        first.SetSlideNumberVisible(true);
        SlideHeaderFooter second = presentation.Slides[1].HeaderFooter;
        second.SetDateTimeVisible(true);
        second.DateTime = DateTimeItem.Fixed("May 2026");

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = roundTrip });

        Assert.AreEqual(!roundTrip, written.Slides[^3].Has(RecordType.HeadersFooters));
        Assert.IsFalse(written.Slides[^1].Has(RecordType.HeadersFooters));
        SlideHeaderFooter[] read = [.. written.Presentation.Slides.Select(static slide => slide.HeaderFooter)];
        WrittenRecord.AreEqual(read.Select(static items => items.IsFooterVisible), true, false, false);
        WrittenRecord.AreEqual(read.Select(static items => items.IsSlideNumberVisible), true, false, false);
        WrittenRecord.AreEqual(read.Select(static items => items.IsDateTimeVisible), false, true, false);
        Assert.AreEqual("Own footer", read[0].FooterText);
        Assert.AreEqual("May 2026", read[1].DateTime!.Text);
    }

    [TestMethod]
    public void Write_Comments_AreReadBack()
    {
        using Presentation presentation = Create(2);
        CommentAuthor first = presentation.CommentAuthors.Add("First Reviewer", "FR");
        CommentAuthor second = presentation.CommentAuthors.Add("Second Reviewer", "SR");
        var created = new DateTimeOffset(2026, 5, 4, 13, 14, 15, 160, TimeSpan.Zero);
        var position = new Point2D(Length.FromInches(1), Length.FromInches(2));
        Comment comment = presentation.Slides[0].Comments.Add(first, "Two\nlines", new CommentOptions { Created = created, Position = position });
        _ = comment.AddReply(second, "An answer", created);
        Comment legacy = presentation.Slides[1].Comments.Add(first, "Legacy", new CommentOptions { Created = created, Position = position, Storage = CommentStorage.Legacy });
        _ = legacy.AddReply(second, "Another answer", created);
        _ = presentation.Slides[1].Comments.Add(second, "On the second slide");

        var written = WrittenPpt.Write(presentation);

        Comment[] read = [.. written.Presentation.Slides[0].Comments];
        Assert.HasCount(1, read);

        // The replies to a modern comment are quoted below it (FR-PPT-364).
        Assert.AreEqual("Two\nlines\n> Second Reviewer: An answer", read[0].Text);
        Assert.AreEqual(("First Reviewer", "FR"), (read[0].Author.Name, read[0].Author.Initials));
        Assert.AreEqual(created, read[0].Created);
        Assert.AreEqual(position, read[0].Position);

        // The answer to a legacy comment, which is a comment in a PPTX file too, is a comment of its own at the place of the question.
        read = [.. written.Presentation.Slides[1].Comments];
        CollectionAssert.AreEqual((string[])["Legacy", "Another answer", "On the second slide"], read.Select(static item => item.Text).ToArray());
        Assert.AreEqual(("Second Reviewer", (Point2D?)position), (read[1].Author.Name, read[1].Position));
        Assert.AreEqual(2, written.Document.Tag("___PPT10").Count(static record => record.Type == RecordType.CommentIndex10));
    }

    [TestMethod]
    public void Write_Shows_AreReadBack()
    {
        using Presentation presentation = Create(4);
        CustomShow show = presentation.CustomShows.Add("Backwards", [presentation.Slides[3], presentation.Slides[0]]);
        _ = presentation.CustomShows.Add("One", [presentation.Slides[1]]);
        SlideShowSettings settings = presentation.SlideShow;
        settings.Mode = SlideShowMode.Kiosk;
        settings.KioskRestart = TimeSpan.FromMinutes(2);
        settings.Loop = true;
        settings.ShowNarration = false;
        settings.ShowAnimation = false;
        settings.UseTimings = false;
        settings.PenColor = ColorSpec.FromSrgb(1, 2, 3);
        settings.Range = SlideShowRange.FromCustomShow(show);

        Presentation read = WrittenPpt.Write(presentation).Presentation;

        WrittenRecord.AreEqual(read.CustomShows.Select(static item => item.Name), "Backwards", "One");
        WrittenRecord.AreEqual(read.CustomShows[0].Slides, read.Slides[3], read.Slides[0]);
        SlideShowSettings actual = read.SlideShow;
        Assert.AreEqual(SlideShowMode.Kiosk, actual.Mode);
        Assert.AreEqual(TimeSpan.FromMinutes(2), actual.KioskRestart);
        Assert.AreEqual(
            (true, false, false, false), (actual.EffectiveLoop, actual.EffectiveShowNarration, actual.EffectiveShowAnimation, actual.EffectiveUseTimings));
        Assert.AreEqual(ColorSpec.FromSrgb(1, 2, 3), actual.PenColor);
        Assert.AreSame(read.CustomShows[0], actual.Range.Show);
    }

    [TestMethod]
    public void Write_SlideRangeOfAShow_IsReadBack()
    {
        using Presentation presentation = Create(4);
        presentation.SlideShow.Range = SlideShowRange.FromSlides(2, 3);

        SlideShowRange range = WrittenPpt.Write(presentation).Presentation.SlideShow.Range;

        Assert.AreEqual((SlideShowRangeKind.Slides, 2, 3), (range.Kind, range.Start, range.End));
    }

    [TestMethod]
    public void Write_NoSettings_WritesNoRecordsForThem()
    {
        using Presentation presentation = Create(1);

        WrittenRecord document = WrittenPpt.Write(presentation).Document;

        Assert.IsFalse(document.Has(RecordType.SlideShowDocInfoAtom));
        Assert.IsFalse(document.Has(RecordType.NamedShows));
        Assert.IsFalse(document.Has(RecordType.PrintOptionsAtom));
        Assert.IsFalse(document.Has(RecordType.CommentIndex10));
    }

    [TestMethod]
    public void Write_Tags_AreReadBack()
    {
        using Presentation presentation = Create(1);
        presentation.CustomData.Tags.Add("DECK", "one");
        presentation.Slides[0].CustomData.Tags.Add("SLIDE", "two");
        presentation.Masters[0].CustomData.Tags.Add("MASTER", "three");

        Presentation read = WrittenPpt.Write(presentation).Presentation;

        Assert.AreEqual(new Tag("DECK", "one"), read.CustomData.Tags.Single());
        Assert.AreEqual(new Tag("SLIDE", "two"), read.Slides[0].CustomData.Tags.Single());
        Assert.AreEqual(new Tag("MASTER", "three"), read.Masters[0].CustomData.Tags.Single());
    }

    [TestMethod]
    [DataRow(PrintWhat.Handouts1)]
    [DataRow(PrintWhat.Handouts2)]
    [DataRow(PrintWhat.Handouts3)]
    [DataRow(PrintWhat.Handouts4)]
    [DataRow(PrintWhat.Handouts6)]
    [DataRow(PrintWhat.Handouts9)]
    [DataRow(PrintWhat.Notes)]
    [DataRow(PrintWhat.Outline)]
    [DataRow(PrintWhat.Slides)]
    public void Write_PrintSettings_AreReadBack(PrintWhat what)
    {
        foreach (PrintColorMode color in Enum.GetValues<PrintColorMode>())
        {
            using Presentation presentation = Create(1);
            PrintSettings print = presentation.Print;
            (print.What, print.ColorMode, print.FrameSlides, print.ScaleToFitPaper, print.PrintHiddenSlides) = (what, color, true, true, true);

            PrintSettings read = WrittenPpt.Write(presentation).Presentation.Print;

            Assert.AreEqual(
                (what, color, true, true, true),
                (read.EffectiveWhat, read.EffectiveColorMode, read.EffectiveFrameSlides, read.EffectiveScaleToFitPaper, read.EffectivePrintHiddenSlides));
        }
    }

    [TestMethod]
    public void Write_Views_AreReadBack()
    {
        using Presentation presentation = Create(1);
        ViewProperties views = presentation.ViewProperties;
        views.ShowComments = false;
        views.LastView = ViewType.SlideSorter;
        views.GridSpacing = new Size2D(Length.FromInches(0.25), Length.FromInches(0.125));
        views.Normal = new NormalViewProperties
        {
            RestoredLeft = new RestoredRegion(Ratio.FromPercent(20)),
            RestoredTop = new RestoredRegion(Ratio.FromPercent(70)),
            VerticalBarState = SplitterBarState.Maximized,
            SnapVerticalSplitter = true,
        };
        views.Slide = new CommonSlideViewProperties { SnapToGrid = false, SnapToObjects = true, ScaleX = new Rational(3, 4), ScaleY = new Rational(3, 4) };
        _ = views.Slide.Guides.Add(DrawingGuideOrientation.Vertical, Length.FromInches(2));

        ViewProperties read = WrittenPpt.Write(presentation).Presentation.ViewProperties;

        Assert.IsFalse(read.EffectiveShowComments);
        Assert.AreEqual(ViewType.SlideSorter, read.EffectiveLastView);
        Assert.AreEqual(views.GridSpacing, read.GridSpacing);
        Assert.AreEqual(Ratio.FromPercent(20), read.Normal!.RestoredLeft!.Value.Size);
        Assert.AreEqual(Ratio.FromPercent(70), read.Normal.RestoredTop!.Value.Size);
        Assert.AreEqual((SplitterBarState.Maximized, true), (read.Normal.EffectiveVerticalBarState, read.Normal.EffectiveSnapVerticalSplitter));
        Assert.AreEqual(
            (false, true, new Rational(3, 4)), (read.Slide!.EffectiveSnapToGrid, read.Slide.EffectiveSnapToObjects, read.Slide.EffectiveScaleX));
        DrawingGuide guide = read.Slide.Guides.Single();
        Assert.AreEqual((DrawingGuideOrientation.Vertical, Length.FromInches(2)), (guide.Orientation, guide.Position));
    }

    [TestMethod]
    [DataRow("ppt-views")]
    [DataRow("ppt-review")]
    public void Write_DeckOfPowerPoint_HasTheSameViewRecords(string name)
    {
        WrittenRecord[] expected = Views(WrittenPpt.ReadCorpus(name)[0]);
        using Presentation presentation = PptCorpus.Load(name);

        WrittenRecord[] actual = Views(WrittenPpt.Write(presentation).Document);

        CollectionAssert.AreEqual(
            expected.Select(static record => (record.Type, record.Instance)).ToArray(), actual.Select(static record => (record.Type, record.Instance)).ToArray());

        static WrittenRecord[] Views(WrittenRecord document)
        {
            return [.. document[RecordType.List].Children.Where(static record => record.Type != RecordType.ProgTags)];
        }
    }

    [TestMethod]
    [DataRow("ja-JP")]
    [DataRow("ko-KR")]
    [DataRow("zh-CN")]
    [DataRow("zh-TW")]
    public void Write_LineBreakRules_AreReadBack(string language)
    {
        using Presentation presentation = Create(1);
        presentation.Kinsoku = new KinsokuSettings { Language = language, InvalidLineStartChars = "!)", InvalidLineEndChars = "([" };

        KinsokuSettings read = WrittenPpt.Write(presentation).Presentation.Kinsoku!;

        Assert.AreEqual((language, "!)", "(["), (read.Language, read.InvalidLineStartChars, read.InvalidLineEndChars));
    }

    [TestMethod]
    [DataRow(true, 1u)]
    [DataRow(false, 0u)]
    public void Write_StrictLineBreaks_AreTheLevelOfTheAtom(bool strict, uint level)
    {
        using Presentation presentation = Create(1);
        presentation.Settings.StrictFirstAndLastChars = strict;

        Assert.AreEqual(level, WrittenPpt.Write(presentation).Environment[RecordType.Kinsoku][RecordType.KinsokuAtom].Number(0));
    }
}
