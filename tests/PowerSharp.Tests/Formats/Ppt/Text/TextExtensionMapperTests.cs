// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>PP9 to PP11 properties of outline text and of shapes (T22.07.03, FR-PPT-109).</summary>
[TestClass]
public sealed class TextExtensionMapperTests
{
    private const ushort Style9 = 0x0FAC;
    private const ushort Style11 = 0x0FB6;

    [TestMethod]
    public void Load_OutlineProperties_ApplyToTheirSlideAndIndex()
    {
        byte[] numbered = PptRecords.Atom(Style9, new ByteWriter().U32(0x3000000).U16(1, 3, 2).U32(0).U32(0).ToArray());
        byte[] smartTags = PptRecords.Atom(Style11, new ByteWriter().U32(0x200).U32(1, 77).ToArray());
        byte[] list = PptRecords.Container(
            0x07D0,
            0,
            PptRecords.Container(
                0x1388,
                0,
                Tag("___PPT9", PptRecords.Container(0x0FAE, 0, OutlineHeader(1, 257), numbered)),
                Tag("___PPT11", PptRecords.Container(0x0FB5, 0, OutlineHeader(1, 257), smartTags))));
        var deck = new PptDeck();
        deck.DocumentRecords.Add(list);
        AddSlide(deck, 256);
        AddSlide(deck, 257);

        using Presentation presentation = deck.Load();

        var numberedBullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 2);
        Assert.AreNotEqual(numberedBullet, Body(presentation.Slides[0], 1).Paragraphs[0].Properties.Bullet);
        Assert.AreNotEqual(numberedBullet, Body(presentation.Slides[1], 0).Paragraphs[0].Properties.Bullet);
        Assert.AreEqual(numberedBullet, Body(presentation.Slides[1], 1).Paragraphs[0].Properties.Bullet);
        PreservedPayload kept = Body(presentation.Slides[1], 1).Preserved.Single();
        Assert.AreEqual(TextExtensionMapper.Style11RecordName, kept.LocalName);
        CollectionAssert.AreEqual(smartTags[8..], kept.Data.ToArray());
    }

    [TestMethod]
    public void Load_ShapeTag_AppliesToTheTextOfTheShape()
    {
        // The PP10 item of the first group of runs names an East Asian and a complex script font.
        byte[] style10 = PptRecords.Atom(0x0FB1, new ByteWriter().U32(0x3000000).U16(0, 1).ToArray());
        byte[] tags = PptRecords.Container(0x1388, 0, Tag("___PPT10", style10));
        // Its references count in the collection of the PP10 extension of the document, not in the one of the environment.
        byte[] fonts = PptRecords.Container(0x03F2, 0, PptRecords.Container(0x07D5, 0, Font(0, "Main"), Font(1, "Other")));
        byte[] fonts10 = PptRecords.Container(0x07D6, 0, Font(0, "East"), Font(1, "Complex"));
        var deck = new PptDeck();
        deck.DocumentRecords.Add(fonts);
        deck.DocumentRecords.Add(PptRecords.Container(0x07D0, 0, PptRecords.Container(0x1388, 0, Tag("___PPT10", fonts10))));
        deck.AddSlide(
            256,
            PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7),
            null,
            PptDeck.Drawing(PptDeck.Shape(2050, 0, 0, 500, 500, text: [PptText.Header(4), PptText.Bytes("abc")], clientData: tags)));

        using Presentation presentation = deck.Load();

        RunProperties run = Body(presentation.Slides[0], 0).Paragraphs[0].Runs.Single().Properties;
        Assert.AreEqual("East", run.EastAsian!.Typeface);
        Assert.AreEqual("Complex", run.ComplexScript!.Typeface);
        Assert.IsNull(run.Latin);
    }

    private static void AddSlide(PptDeck deck, uint id)
    {
        byte[] bullet = PptRecords.Atom(PptText.StyleType, new ByteWriter().U32(5).U16(0).U32(1).U16(1).U32(5).U32(0).ToArray());
        deck.AddSlide(
            id,
            PptDeck.SlideAtom(1, PptDeck.MasterId, 7, PptDeck.Title, PptDeck.Body),
            [PptText.Header(0), PptText.Bytes("Head"), bullet, PptText.Header(1), PptText.Bytes("Body"), bullet],
            PptDeck.Drawing(
                PptDeck.Shape(2050, 288, 173, 5472, 893, PptDeck.Title, 0, 0, [PptRecords.Atom(0x0F9E, PptRecords.U32(0))]),
                PptDeck.Shape(2051, 288, 1008, 5472, 3859, PptDeck.Body, 1, 0, [PptRecords.Atom(0x0F9E, PptRecords.U32(1))])));
    }

    private static TextBody Body(Slide slide, int index)
    {
        return ((AutoShape)slide.Shapes.Shapes[index]).TextBody!;
    }

    private static byte[] OutlineHeader(ushort index, uint slideId)
    {
        return PptRecords.Atom(0x0FAF, PptRecords.U32(slideId, 1), index);
    }

    private static byte[] Tag(string name, byte[] data)
    {
        return PptRecords.Container(0x138A, 0, PptRecords.CString(0, name), PptRecords.Atom(0x138B, data));
    }

    private static byte[] Font(ushort instance, string name)
    {
        byte[] body = new byte[68];
        _ = System.Text.Encoding.Unicode.GetBytes(name, 0, name.Length, body, 0);
        return PptRecords.Atom(0x0FB7, body, instance);
    }
}
