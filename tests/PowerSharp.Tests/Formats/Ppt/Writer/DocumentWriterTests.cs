// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="DocumentWriter"/>, <see cref="FontTableBuilder"/> and <see cref="PptPresentationWriter"/> (T22.19.01, FR-PPT-315, FR-PPT-337): the children of the document
/// container are in the order that PowerPoint 16.0 writes, fonts have indexes and hints, and the settings of the document are read back.
/// </summary>
[TestClass]
public sealed class DocumentWriterTests
{
    private static readonly Rect2D s_frame = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(3));

    // Records of the document that later stories write: sounds of animations and transitions, table styles.
    private static readonly RecordType[] s_later = [RecordType.SoundCollection, RecordType.RoundTripCustomTableStyles12Atom];

    private static Presentation CreateWithText(string typeface = "Verdana")
    {
        var presentation = Presentation.Create();
        AutoShape box = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTextBox(s_frame, "Text");
        ((Run)box.TextBody!.Paragraphs[0].Items[0]).Properties.Latin = new TextFont(typeface, "020B0604030504040204", 34, 0);
        return presentation;
    }

    private static string GetName(WrittenRecord entity)
    {
        return Encoding.Unicode.GetString(entity.Body, 0, 64).TrimEnd('\0');
    }

    // The head of an embedded OpenType file: its length, its version and the magic number at 34.
    private static byte[] CreateEot()
    {
        byte[] data = new byte[100];
        data[0] = 100;
        (data[8], data[9], data[10]) = (1, 0, 2);
        (data[34], data[35]) = (0x4C, 0x50);
        return data;
    }

    [TestMethod]
    [DataRow("ppt-basic")]
    [DataRow("ppt-review")]
    [DataRow("ppt-round-trip")]
    [DataRow("ppt-views")]
    public void Write_DeckOfPowerPoint_HasTheChildrenInTheSameOrder(string name)
    {
        WrittenRecord source = WrittenPpt.ReadCorpus(name)[0];
        using Presentation presentation = PptCorpus.Load(name);

        WrittenRecord document = WrittenPpt.Write(presentation).Document;

        RecordType[] expected = [.. source.ChildTypes.Except(s_later)];
        CollectionAssert.AreEqual(expected, document.ChildTypes.Distinct().ToArray(), string.Join(' ', document.ChildTypes));
        CollectionAssert.AreEqual(source[RecordType.Environment].ChildTypes, document[RecordType.Environment].ChildTypes);
        CollectionAssert.AreEqual(
            source[RecordType.DrawingGroup][RecordType.OfficeArtDggContainer].ChildTypes.Where(static type => type != RecordType.OfficeArtBStoreContainer).ToArray(),
            document[RecordType.DrawingGroup][RecordType.OfficeArtDggContainer].ChildTypes.Where(static type => type != RecordType.OfficeArtBStoreContainer).ToArray());
        CollectionAssert.AreEqual(source[RecordType.DocumentAtom].Body, document[RecordType.DocumentAtom].Body.Zip(source[RecordType.DocumentAtom].Body)
            .Select(static (pair, index) => index is >= 24 and < 28 ? pair.Second : pair.First).ToArray());
    }

    [TestMethod]
    public void Write_AllParts_AreInOrder()
    {
        using Presentation presentation = CreateWithText();
        _ = presentation.CustomShows.Add("Short", [presentation.Slides[0]]);
        presentation.SlideShow.Loop = true;
        presentation.Print.FrameSlides = true;
        _ = presentation.Slides[0].EnsureNotes();

        WrittenRecord document = WrittenPpt.Write(presentation).Document;

        RecordType[] expected =
        [
            RecordType.DocumentAtom, RecordType.Environment, RecordType.DrawingGroup, RecordType.SlideListWithText, RecordType.List, RecordType.HeadersFooters, RecordType.HeadersFooters,
            RecordType.SlideListWithText, RecordType.SlideListWithText, RecordType.SlideShowDocInfoAtom, RecordType.NamedShows, RecordType.PrintOptionsAtom, RecordType.EndDocumentAtom,
        ];
        CollectionAssert.AreEqual(expected, document.ChildTypes, string.Join(' ', document.ChildTypes));
        WrittenRecord.AreEqual(document.Children.Where(static record => record.Type == RecordType.SlideListWithText).Select(static record => record.Instance), 1, 0, 2);
    }

    [TestMethod]
    public void Write_Fonts_HaveTheIndexesOfTheRunsAndTheirHints()
    {
        using Presentation presentation = CreateWithText();

        var written = WrittenPpt.Write(presentation);

        WrittenRecord[] fonts = written.Environment[RecordType.FontCollection].Children;
        CollectionAssert.AreEqual(Enumerable.Range(0, fonts.Length).ToArray(), fonts.Select(static font => font.Instance).ToArray());
        string[] names = [.. fonts.Select(GetName)];
        CollectionAssert.AllItemsAreUnique(names);
        int verdana = Array.IndexOf(names, "Verdana");
        Assert.IsGreaterThan(0, verdana);

        // Character set 0, no flags, a TrueType font, and the pitch and family of the run.
        CollectionAssert.AreEqual(new byte[] { 0, 0, 4, 34 }, fonts[verdana].Body[64..]);

        // The run has the font as a mask bit and its index as the first value.
        byte[] style = written.Slides[^1].All.First(static record => record.Type == RecordType.StyleTextPropAtom).Body;
        Assert.AreEqual(verdana, style[18]);
        var read = (Run)written.Presentation.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.Placeholder is null).TextBody!.Paragraphs[0].Items[0];
        Assert.AreEqual("Verdana", read.GetEffective().Latin.Typeface);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Write_EmbeddedFont_IsInTheCollectionWhenAskedFor(bool embed)
    {
        using Presentation presentation = CreateWithText("Own Font");
        byte[] data = CreateEot();
        presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont("Own Font"), new Content(data), italic: new Content(data)));

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { EmbedFonts = embed });

        WrittenRecord[] blobs = [.. written.Environment[RecordType.FontCollection].Children.Where(static record => record.Type == RecordType.FontEmbedDataBlob)];
        CollectionAssert.AreEqual(embed ? [0, 2] : Array.Empty<int>(), blobs.Select(static blob => blob.Instance).ToArray());
        Assert.IsTrue(blobs.All(blob => blob.Body.SequenceEqual(data)));
    }

    [TestMethod]
    public void Write_Settings_AreReadBack()
    {
        using Presentation presentation = CreateWithText();
        presentation.SlideSize = new SlideSize(Length.FromInches(8), Length.FromInches(5));
        presentation.NotesSize = new Size2D(Length.FromInches(6), Length.FromInches(9));
        presentation.FirstSlideNumber = 7;
        presentation.Settings.RightToLeft = true;
        presentation.Settings.ShowSpecialPlaceholdersOnTitleSlide = false;
        presentation.Settings.SaveSubsetFonts = true;
        presentation.Settings.RemovePersonalInfoOnSave = true;
        presentation.Settings.ServerZoom = Ratio.FromPercent(75);
        presentation.Properties.Core.Title = "A title";

        var written = WrittenPpt.Write(presentation);

        Presentation read = written.Presentation;
        Assert.AreEqual(presentation.SlideSize, read.SlideSize);
        Assert.AreEqual(presentation.NotesSize, read.NotesSize);
        Assert.AreEqual(7, read.FirstSlideNumber);
        Assert.IsTrue(read.Settings.RightToLeft);
        Assert.IsFalse(read.Settings.ShowSpecialPlaceholdersOnTitleSlide);
        Assert.IsTrue(read.Settings.SaveSubsetFonts);
        Assert.IsTrue(read.Settings.RemovePersonalInfoOnSave);
        Assert.AreEqual("A title", read.Properties.Core.Title);
        WrittenRecord atom = written.Document[RecordType.DocumentAtom];
        Assert.AreEqual(75_000u * atom.Number(20), 100_000u * atom.Number(16));
    }

    [TestMethod]
    public void Write_PreservedRecords_AreOnTheirPlaces()
    {
        using Presentation presentation = CreateWithText();
        byte[] unknown = [0, 0, 0x99, 0x12, 2, 0, 0, 0, 7, 8];
        byte[] group = [0, 0, 0x1A, 0xF1, 4, 0, 0, 0, 1, 2, 3, 4];
        byte[] album = [0, 0, 0xB2, 0x36, 1, 0, 0, 0, 5];
        foreach (byte[] record in (byte[][])[unknown, group, album])
        {
            presentation.Settings.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, "record", record));
        }

        WrittenRecord document = WrittenPpt.Write(presentation).Document;

        WrittenRecord.AreEqual(document.ChildTypes[^2..], (RecordType)0x1299, RecordType.EndDocumentAtom);
        Assert.IsTrue(document[RecordType.DrawingGroup].Has(RecordType.OfficeArtColorMRUContainer));
        Assert.IsTrue(document.Tag("___PPT10").Any(static record => record.Type == RecordType.PhotoAlbumInfo10Atom));
    }

    [TestMethod]
    public void Write_PersistObjects_AreInTheOrderOfTheListAndHaveTheirIdentifiers()
    {
        using Presentation presentation = PptCorpus.Load("ppt-round-trip");
        var written = WrittenPpt.Write(presentation);

        // The document, the masters, the notes master and pages, the directory and the edit record.
        uint[] ids = [.. written.Document.All.Where(static record => record.Type == RecordType.SlidePersistAtom).Select(static atom => atom.Number(0))];
        CollectionAssert.AllItemsAreUnique(ids);
        WrittenRecord.AreEqual(written.Records[^2..].Select(static record => record.Type), RecordType.PersistDirectoryAtom, RecordType.UserEditAtom);
        Assert.HasCount(ids.Length + 3 + (presentation.NotesMaster is null ? 0 : 1), written.Records);
    }

    [TestMethod]
    public void Write_Twice_GivesEqualBytes()
    {
        using Presentation presentation = PptCorpus.Load("ppt-basic");

        CollectionAssert.AreEqual(WrittenPpt.Write(presentation).File, WrittenPpt.Write(presentation).File);
    }

    [TestMethod]
    public void Format_DoesNotWriteYet()
    {
        using Presentation presentation = CreateWithText();
        using var output = new MemoryStream();

        _ = Assert.Throws<FeatureNotSupportedException>(() => presentation.Save(output, DocumentFormat.Ppt));
    }

    private sealed class Content(byte[] data) : IBlobSource
    {
        public long Length => data.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(data, writable: false);
        }
    }
}
