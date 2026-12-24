// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="SlideWriter"/> (T22.19.03, FR-PPT-317, FR-PPT-318, FR-PPT-402): the layout type of every slide, notes pages with a slide image, the notes master and the
/// handout master.
/// </summary>
[TestClass]
public sealed class SlideWriterTests
{
    private static readonly SlideLayoutType[] s_types = [.. Enum.GetValues<SlideLayoutType>().Where(static type => type != SlideLayoutType.Unknown)];

    private static readonly PptSaveOptions s_plain = new() { WriteRoundTripRecords = false };

    private static Presentation CreateSlideOfEveryType()
    {
        var presentation = Presentation.Create();
        foreach (SlideLayoutType type in s_types)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts.Add(type, "Layout " + type));
        }

        return presentation;
    }

    [TestMethod]
    public void Write_EveryLayoutType_HasTheGeometryOfItsRow()
    {
        using Presentation presentation = CreateSlideOfEveryType();

        var written = WrittenPpt.Write(presentation, s_plain);

        WrittenRecord[] slides = written.Slides[^s_types.Length..];
        int known = 0;
        for (int i = 0; i < slides.Length; i++)
        {
            WrittenRecord atom = slides[i][RecordType.SlideAtom];
            SlideLayoutRow row = SlideWriter.GetLayoutRow(presentation.Slides[i]);
            Assert.AreEqual((uint)row.Geometry, atom.Number(0), s_types[i].ToString());
            CollectionAssert.AreEqual(row.Placeholders, atom.Body[4..(4 + row.Placeholders.Length)], s_types[i].ToString());
            Assert.IsTrue(atom.Body[(4 + row.Placeholders.Length)..12].All(static value => value == 0));
            known += row.Type == s_types[i] ? 1 : 0;
        }

        // The other types are newer than the format and have the nearest row.
        Assert.IsGreaterThan(25, known);
        Assert.HasCount(s_types.Length, written.Presentation.Slides);
    }

    [TestMethod]
    [DataRow(SlideLayoutType.Title, 0u)]
    [DataRow(SlideLayoutType.SingleObject, 1u)]
    [DataRow(SlideLayoutType.TitleOnly, 7u)]
    [DataRow(SlideLayoutType.TwoObjects, 8u)]
    [DataRow(SlideLayoutType.FourObjects, 14u)]
    [DataRow(SlideLayoutType.ObjectOnly, 15u)]
    [DataRow(SlideLayoutType.Blank, 16u)]
    public void Write_LayoutType_HasTheNumberOfTheStandard(SlideLayoutType type, uint geometry)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts.Add(type, "Own"));

        Assert.AreEqual(geometry, WrittenPpt.Write(presentation, s_plain).Slides[^1][RecordType.SlideAtom].Number(0));
    }

    [TestMethod]
    public void Write_WithRoundTripRecords_EveryLayoutIsReadBack()
    {
        using Presentation presentation = CreateSlideOfEveryType();

        var written = WrittenPpt.Write(presentation);

        // PowerPoint 16.0 writes the blank type for every slide and has the layout in the content master.
        Assert.IsTrue(written.Slides.All(static slide => slide[RecordType.SlideAtom].Number(0) == (uint)PptSlideGeometry.Blank));
        CollectionAssert.AreEqual(
            presentation.Slides.Select(static slide => slide.Layout!.Name + slide.Layout.LayoutType).ToArray(),
            written.Presentation.Slides.Select(static slide => slide.Layout!.Name + slide.Layout.LayoutType).ToArray());
    }

    [TestMethod]
    [DataRow("ppt-basic")]
    [DataRow("ppt-round-trip")]
    [DataRow("ppt-links")]
    [DataRow("ppt-animation")]
    public void Write_DeckOfPowerPoint_HasTheChildrenInTheSameOrder(string name)
    {
        WrittenRecord[] source = WrittenPpt.ReadCorpus(name);
        using Presentation presentation = PptCorpus.Load(name);

        var written = WrittenPpt.Write(presentation);

        foreach (RecordType type in (RecordType[])[RecordType.Slide, RecordType.Notes])
        {
            string[] expected = [.. source.Where(record => record.Type == type).Select(Describe)];
            string[] actual = [.. written.Records.Where(record => record.Type == type).Select(Describe)];
            CollectionAssert.AreEqual(expected, actual, string.Join('\n', actual));
        }

        // PowerPoint keeps a time stamp in the tags of each page and writes a transition record more often. The XML of the timing is what FR-PPT-327 asks for; PowerPoint 16.0 leaves it out.
        static string Describe(WrittenRecord page)
        {
            return string.Join(' ', page.ChildTypes.Where(static type => type is not (RecordType.ProgTags or RecordType.SlideShowSlideInfoAtom or RecordType.RoundTripAnimationAtom12Atom or RecordType.RoundTripAnimationHashAtom12Atom)));
        }
    }

    [TestMethod]
    public void Write_HiddenAndNamedSlides_AreReadBack()
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        Slide first = presentation.Slides.Add(layout);
        Slide second = presentation.Slides.Add(layout);
        (first.Name, second.Hidden, second.ShowMasterShapes) = ("Opening", true, false);

        SlideCollection read = WrittenPpt.Write(presentation).Presentation.Slides;

        Assert.AreEqual("Opening", read[0].Name);
        WrittenRecord.AreEqual(read.Select(static slide => slide.Hidden), false, true);
        WrittenRecord.AreEqual(read.Select(static slide => slide.ShowMasterShapes), true, false);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Write_NotesWithoutASlideImage_GetOne(bool roundTrip)
    {
        using var presentation = Presentation.Create();
        NotesSlide notes = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).EnsureNotes();
        notes.Text = "What to say";
        foreach (Shape shape in notes.Shapes.Shapes.Where(static shape => shape.Placeholder?.Type == PlaceholderType.SlideImage).ToArray())
        {
            _ = notes.Shapes.Shapes.Remove(shape);
        }

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = roundTrip });

        WrittenRecord page = written.Notes[^1];
        Assert.AreEqual(written.Document[RecordType.SlideListWithText, 0][RecordType.SlidePersistAtom].Number(12), page[RecordType.NotesAtom].Number(0));
        byte[] first = page.All.First(static record => record.Type == RecordType.PlaceholderAtom).Body;
        Assert.AreEqual(0x0B, first[4]);
        NotesSlide read = written.Presentation.Slides[0].Notes!;
        Assert.AreEqual("What to say", read.Text);
        Assert.IsTrue(read.Shapes.Shapes.Any(static shape => shape.Placeholder?.Type == PlaceholderType.SlideImage));
    }

    [TestMethod]
    public void Write_NotesAndHandoutMasters_AreReadBack()
    {
        using var presentation = Presentation.Create();
        NotesMaster notes = presentation.EnsureNotesMaster();
        HandoutMaster handout = presentation.EnsureHandoutMaster();
        notes.NotesStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Length.FromPoints(17);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord atom = written.Document[RecordType.DocumentAtom];
        Assert.AreNotEqual(0u, atom.Number(24));
        Assert.AreNotEqual(0u, atom.Number(28));
        Assert.AreEqual(Length.FromPoints(17), written.Presentation.NotesMaster!.NotesStyle.GetOrCreateLevel(0).DefaultRunProperties.Size);
        CollectionAssert.AreEqual(Types(notes), Types(written.Presentation.NotesMaster));
        CollectionAssert.AreEqual(Types(handout), Types(written.Presentation.HandoutMaster!));

        static PlaceholderType?[] Types(SlideBase page)
        {
            return [.. page.Shapes.Shapes.Select(static shape => shape.Placeholder?.Type)];
        }
    }

    [TestMethod]
    public void Write_Stage_IsCalledOncePerPageAndShape()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        _ = slide.EnsureNotes();
        var stage = new CountingStage();

        var written = WrittenPpt.Write(presentation, null, stage);

        int pages = written.MainMasters.Length + written.Slides.Length + written.Notes.Length;
        Assert.HasCount(pages, stage.Drawings);
        Assert.HasCount(pages, stage.Pages);
        CollectionAssert.AllItemsAreUnique(stage.Pages);
        CollectionAssert.IsSubsetOf(slide.Shapes.Shapes.ToArray(), stage.Shapes);
    }

    private sealed class CountingStage : PptContentStage
    {
        internal List<PptPageEntry> Drawings { get; } = [];

        internal List<PptPageEntry> Pages { get; } = [];

        internal List<Shape> Shapes { get; } = [];

        internal override void WriteDrawing(RecordWriter writer, PptPageEntry page, PptWriteContext context)
        {
            Drawings.Add(page);
            base.WriteDrawing(writer, page, context);
        }

        internal override void WriteShapeRecords(RecordWriter writer, Shape shape, PptPageEntry page)
        {
            Shapes.Add(shape);
        }

        internal override void WritePageRecords(RecordWriter writer, PptPageEntry page)
        {
            Pages.Add(page);
        }
    }
}
