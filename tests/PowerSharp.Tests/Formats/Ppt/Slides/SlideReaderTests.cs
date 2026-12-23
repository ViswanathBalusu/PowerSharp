// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.Slides;

/// <summary>Slides (T22.05.01, FR-PPT-060 to FR-PPT-063, FR-PPT-070, FR-PPT-074, FR-PPT-075).</summary>
[TestClass]
public sealed class SlideReaderTests
{
    [TestMethod]
    [DataRow(7, PlaceholderType.DateTime)]
    [DataRow(8, PlaceholderType.SlideNumber)]
    [DataRow(9, PlaceholderType.Footer)]
    public void Load_HeaderFooterRoundTripAtom_MakesThePlainShapeAPlaceholder(int id, PlaceholderType expected)
    {
        var deck = new PptDeck();
        deck.DocumentRecords.Add(PptDeck.HeadersFooters(3, 0, 1 | 2 | 8 | 32, null, null, "All"));
        byte[] atom = PptRecords.Atom(0x0420, [(byte)id]);
        deck.AddSlide(
            256,
            PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7),
            null,
            PptDeck.Drawing(PptDeck.Shape(2050, 10, 10, 500, 500, text: [PptText.Header(4), PptText.Bytes("own")], clientData: atom)));

        using Presentation presentation = deck.Load();

        // The items that the slide has are not made a second time from the settings.
        Assert.HasCount(1, presentation.Slides[0].Shapes.Shapes.Where(s => s.Placeholder?.Type == expected));
        Assert.AreEqual("own", ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Text);
        Assert.AreEqual(expected, presentation.Slides[0].Shapes.Shapes[0].Placeholder!.Value.Type);
        Assert.IsNotNull(presentation.Slides[0].Shapes.Shapes[0].ExplainPlaceholderBinding().Parent);
    }

    [TestMethod]
    [DataRow(0x0420, 0x0D)]
    [DataRow(0x0420, 0xFF)]
    [DataRow(0x0BDD, 0x1A)]
    public void Load_RoundTripAtomThatDoesNotFit_LeavesAPlainShape(int type, int id)
    {
        var deck = new PptDeck();
        byte[] atom = PptRecords.Atom((ushort)type, [(byte)id]);
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing(PptDeck.Shape(2050, 0, 0, 500, 500, clientData: atom)));

        using Presentation presentation = deck.Load();

        Assert.IsNull(presentation.Slides[0].Shapes.Shapes[0].Placeholder);
    }

    [TestMethod]
    [DataRow(0x19, PlaceholderType.Object, PlaceholderOrientation.Vertical)]
    [DataRow(0x1A, PlaceholderType.Picture, PlaceholderOrientation.Horizontal)]
    [DataRow(0x0D, PlaceholderType.Object, PlaceholderOrientation.Horizontal)]
    public void Load_NewPlaceholderAtom_ReplacesTheTypeOfTheMarker(int id, PlaceholderType type, PlaceholderOrientation orientation)
    {
        var deck = new PptDeck();
        byte[] atom = PptRecords.Atom(0x0BDD, [(byte)id]);
        deck.AddSlide(
            256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing(PptDeck.Shape(2050, 0, 0, 500, 500, 0x13, clientData: atom)));

        using Presentation presentation = deck.Load();

        Placeholder marker = presentation.Slides[0].Shapes.Shapes[0].Placeholder!.Value;
        Assert.AreEqual(type, marker.Type);
        Assert.AreEqual(orientation, marker.Orientation);
    }

    private const int FollowAll = 7;
    private const uint TitleAndBody = 1;
    private const uint Blank = 0x10;

    [TestMethod]
    public void Load_TitleAndBody_BindsPlaceholdersAndOutlineText()
    {
        var deck = new PptDeck();
        deck.AddSlide(
            256,
            PptDeck.SlideAtom(TitleAndBody, PptDeck.MasterId, FollowAll, PptDeck.Title, PptDeck.Body),
            [PptText.Header(0), PptText.Bytes("Heading"), PptText.Header(1), PptText.Bytes("One\rTwo")],
            PptDeck.Drawing(
                PptDeck.Shape(2050, 288, 173, 5472, 893, PptDeck.Title, 0, 0, [PptRecords.Atom(0x0F9E, PptRecords.U32(0))]),
                PptDeck.Shape(2051, 288, 1008, 5472, 3859, PptDeck.Body, 1, 0, [PptRecords.Atom(0x0F9E, PptRecords.U32(1))])));

        using Presentation presentation = deck.Load();

        Slide slide = presentation.Slides.Single();
        Assert.AreEqual(256u, slide.Id);
        Assert.AreEqual(SlideLayoutType.SingleObject, slide.Layout!.LayoutType);
        Assert.AreSame(presentation.Masters.Single(), slide.Layout.Master);
        Shape[] shapes = [.. slide.Shapes.Shapes];
        Assert.AreEqual(PlaceholderType.Title, shapes[0].Placeholder!.Value.Type);
        Assert.AreEqual("Heading", ((AutoShape)shapes[0]).TextBody!.Paragraphs.Single().Runs.Single().Text);
        Assert.HasCount(2, ((AutoShape)shapes[1]).TextBody!.Paragraphs);
        Assert.AreEqual(1u, shapes[1].Placeholder!.Value.Index);
        Assert.IsNotNull(shapes[1].ExplainPlaceholderBinding().Parent);
        Assert.IsNull(shapes[0].DeclaredTransform, "The frame is the one of the layout.");
        Assert.AreEqual(DocumentFormat.Ppt, presentation.SourceFormat);
    }

    [TestMethod]
    [DataRow(7, true, false)]
    [DataRow(6, false, false)]
    [DataRow(3, true, true)]
    [DataRow(2, false, true)]
    public void Load_Flags_ShowMasterShapesAndBackground(int flags, bool showsMaster, bool ownBackground)
    {
        var deck = new PptDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(Blank, PptDeck.MasterId, flags), null, PptDeck.Drawing(PptDeck.Background(2049)));

        using Presentation presentation = deck.Load();

        Assert.AreEqual(showsMaster, presentation.Slides[0].ShowMasterShapes);
        Assert.AreEqual(ownBackground, presentation.Slides[0].Background.Properties is not null);
    }

    [TestMethod]
    public void Load_NameAndHidden()
    {
        var deck = new PptDeck();
        byte[] show = new byte[16];
        show[10] = 4;
        deck.AddSlide(256, PptDeck.SlideAtom(Blank, PptDeck.MasterId, FollowAll), null, PptRecords.Atom(0x03F9, show), PptRecords.CString(3, "Agenda"));
        show = new byte[16];
        show[10] = 0xFB;
        deck.AddSlide(257, PptDeck.SlideAtom(Blank, PptDeck.MasterId, FollowAll), null, PptRecords.Atom(0x03F9, show));

        using Presentation presentation = deck.Load();

        Assert.IsTrue(presentation.Slides[0].Hidden);
        Assert.AreEqual("Agenda", presentation.Slides[0].Name);
        Assert.IsFalse(presentation.Slides[1].Hidden);
    }

    [TestMethod]
    public void Load_DuplicateSlideId_IsRenumberedWithPS2208()
    {
        var deck = new PptDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(Blank, PptDeck.MasterId, FollowAll));
        deck.AddSlide(256, PptDeck.SlideAtom(Blank, PptDeck.MasterId, FollowAll));

        using Presentation presentation = deck.Load();

        Assert.HasCount(2, presentation.Slides);
        Assert.AreEqual(256u, presentation.Slides[0].Id);
        Assert.AreNotEqual(256u, presentation.Slides[1].Id);
        CollectionAssert.Contains(deck.Codes, "PS2208");
    }

    [TestMethod]
    public void Load_UnknownMaster_UsesTheFirstOneWithPS2208()
    {
        var deck = new PptDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(Blank, 0x80000077, FollowAll));

        using Presentation presentation = deck.Load();

        Assert.AreSame(presentation.Masters[0], presentation.Slides[0].Layout!.Master);
        CollectionAssert.Contains(deck.Codes, "PS2208");
    }

    [TestMethod]
    public void Load_SlideSyncInfo_IsPreservedWithItsHeader()
    {
        byte[] record = PptRecords.Container(0x3714, 0, PptRecords.CString(0, "server"));
        var deck = new PptDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(Blank, PptDeck.MasterId, FollowAll), null, record);

        using Presentation presentation = deck.Load();

        CollectionAssert.AreEqual(record, presentation.Slides[0].Preserved.Single().Data.ToArray());
    }

    [TestMethod]
    public void Load_OwnColorScheme_GetsADerivedMaster()
    {
        byte[] scheme = PptDeck.Scheme(0xFFFFFF, 0, 0x111111, 0x222222, 0xAA0000, 0x00AA00, 0x0000AA, 0xAAAAAA);
        var deck = new PptDeck();
        deck.AddSlide(256, PptDeck.SlideAtom(TitleAndBody, PptDeck.MasterId, 5, PptDeck.Title, PptDeck.Body), null, scheme);
        deck.AddSlide(257, PptDeck.SlideAtom(TitleAndBody, PptDeck.MasterId, 5, PptDeck.Title, PptDeck.Body), null, scheme);
        deck.AddSlide(258, PptDeck.SlideAtom(TitleAndBody, PptDeck.MasterId, FollowAll, PptDeck.Title, PptDeck.Body));

        using Presentation presentation = deck.Load();

        Assert.HasCount(2, presentation.Masters);
        Assert.AreSame(presentation.Slides[0].Layout, presentation.Slides[1].Layout);
        Assert.AreSame(presentation.Masters[1], presentation.Slides[0].Layout!.Master);
        Assert.AreSame(presentation.Masters[0], presentation.Slides[2].Layout!.Master);
    }
}
