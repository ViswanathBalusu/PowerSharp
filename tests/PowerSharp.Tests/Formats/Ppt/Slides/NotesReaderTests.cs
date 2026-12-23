// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.Slides;

/// <summary>Notes pages and the notes master (T22.05.02, FR-PPT-071, FR-PPT-072).</summary>
[TestClass]
public sealed class NotesReaderTests
{
    [TestMethod]
    public void Load_Notes_HaveTextImageAndFlags()
    {
        // The notes style of the main master: one level with 12 points.
        byte[] style = PptRecords.Atom(0x0FA3, new ByteWriter().U16(1).U32(0).U32(0x20000).U16(12).ToArray(), 2);
        var deck = new PptDeck(style);
        deck.SetNotesMaster(PptDeck.Drawing(
            PptDeck.Shape(3074, 720, 432, 3600, 2592, 5, 0),
            PptDeck.Shape(3075, 576, 2736, 3744, 5328, 6, 1, 0, [PptText.Header(2), PptText.Bytes("Notes style")])));
        byte[] atom = PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(System.MemoryExtensions.AsSpan(atom, 8 + 16), 512);
        deck.AddSlide(256, atom);
        deck.AddNotes(
            512,
            256,
            6,
            PptDeck.Drawing(
                PptDeck.Shape(4098, 720, 432, 3600, 2592, PptDeck.NotesSlideImage, 0),
                PptDeck.Shape(4099, 576, 2736, 3744, 5328, PptDeck.NotesBody, 1, 0, [PptText.Header(2), PptText.Bytes("Say hello")])));

        using Presentation presentation = deck.Load();

        Assert.AreEqual(Length.FromPoints(12), presentation.NotesMaster!.NotesStyle.GetLevel(0)!.DefaultRunProperties.Size);
        NotesSlide notes = presentation.Slides[0].Notes!;
        Assert.AreEqual("Say hello", notes.Text);
        Assert.IsFalse(notes.ShowMasterShapes);
        Assert.AreEqual(PlaceholderType.SlideImage, notes.Shapes.Shapes[0].Placeholder!.Value.Type);
    }

    [TestMethod]
    [DataRow("ppt-basic")]
    [DataRow("ppt-basic-legacy")]
    public void Load_RealDeck_HasTheNotesOfThePowerPointConversion(string name)
    {
        using Presentation actual = PptCorpus.Load(name);
        using Presentation expected = PptCorpus.Load("ppt-basic-legacy-converted");

        Assert.HasCount(expected.Slides.Count, actual.Slides);
        int count = 0;
        for (int i = 0; i < expected.Slides.Count; i++)
        {
            Assert.AreEqual(expected.Slides[i].Notes?.Text, actual.Slides[i].Notes?.Text);
            if (actual.Slides[i].Notes is { } notes)
            {
                count++;
                Assert.Contains(PlaceholderType.SlideImage, notes.Shapes.Shapes.Select(static s => s.Placeholder?.Type));
            }
        }

        Assert.IsGreaterThan(0, count);
        Assert.AreEqual(
            expected.NotesMaster!.NotesStyle.GetLevel(0)!.DefaultRunProperties.Size, actual.NotesMaster!.NotesStyle.GetLevel(0)!.DefaultRunProperties.Size);
    }

    [TestMethod]
    public void Load_SlideWithoutNotes_HasNone()
    {
        var deck = new PptDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7));

        using Presentation presentation = deck.Load();

        Assert.IsNull(presentation.Slides[0].Notes);
        Assert.IsNull(presentation.NotesMaster);
    }
}
