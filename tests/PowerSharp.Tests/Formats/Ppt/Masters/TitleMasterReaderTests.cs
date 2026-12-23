// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.Masters;

/// <summary>Title masters (T22.04.02, FR-PPT-066, FR-PPT-110). The records are those of a title master of PowerPoint 97 to 2003.</summary>
[TestClass]
public sealed class TitleMasterReaderTests
{
    private const uint TitleMasterId = 0x80000001;

    [TestMethod]
    public void Load_TitleMaster_IsTheTitleLayoutOfItsMaster()
    {
        // The style of centered bodies: a first level with 20 points.
        var deck = new PptDeck(PptRecords.Atom(0x0FA3, new ByteWriter().U16(1).U16(0).U32(0).U32(0x20000).U16(20).ToArray(), 5));
        deck.AddTitleMaster(
            TitleMasterId,
            PptDeck.SlideAtom(2, PptDeck.MasterId, 6, PptDeck.CenterTitle, PptDeck.SubTitle),
            PptDeck.Drawing(
                PptDeck.Shape(2050, 432, 1342, 5328, 2268, PptDeck.CenterTitle, 0, 0, [PptText.Header(6), PptText.Bytes("Title")]),
                PptDeck.Shape(2051, 864, 2448, 4896, 3552, PptDeck.SubTitle, 1, 0, [PptText.Header(5), PptText.Bytes("Subtitle")]),
                PptDeck.Shape(2052, 0, 0, 100, 100)));
        deck.AddSlide(
            256,
            PptDeck.SlideAtom(0, TitleMasterId, 7, PptDeck.SlideCenterTitle, PptDeck.SlideSubTitle),
            null,
            PptDeck.Drawing(PptDeck.Shape(3074, 864, 2448, 4896, 3552, PptDeck.SlideSubTitle, 1, 0, [PptText.Header(5), PptText.Bytes("Sub")])));
        deck.AddSlide(257, PptDeck.SlideAtom(0, PptDeck.MasterId, 7, PptDeck.SlideCenterTitle, PptDeck.SlideSubTitle));

        using Presentation presentation = deck.Load();

        SlideLayout layout = presentation.Masters.Single().Layouts.Single();
        Assert.AreEqual(SlideLayoutType.Title, layout.LayoutType);
        Assert.IsFalse(layout.ShowMasterShapes);
        PptText.AssertSequence(
            [.. layout.Shapes.Shapes.Select(static s => s.Placeholder?.Type)], PlaceholderType.CenteredTitle, PlaceholderType.Subtitle, null);
        Assert.AreEqual(
            Length.FromPoints(20), ((AutoShape)layout.Shapes.Shapes[1]).TextBody!.ListStyle.GetLevel(0)!.DefaultRunProperties.Size);
        Assert.AreSame(layout, presentation.Slides[0].Layout);
        Assert.AreSame(layout, presentation.Slides[1].Layout);
        Shape subtitle = presentation.Slides[0].Shapes.Shapes[0];
        Assert.IsNull(subtitle.DeclaredTransform);
        Assert.AreSame(layout.Shapes.Shapes[1], subtitle.ExplainPlaceholderBinding().Parent);
    }

    [TestMethod]
    public void Load_SecondTitleMaster_KeepsItsSlides()
    {
        var deck = new PptDeck();
        deck.AddTitleMaster(TitleMasterId, PptDeck.SlideAtom(2, PptDeck.MasterId, 7));
        deck.AddTitleMaster(TitleMasterId + 1, PptDeck.SlideAtom(2, PptDeck.MasterId, 7));
        deck.AddSlide(256, PptDeck.SlideAtom(0, TitleMasterId + 1, 7));
        deck.AddSlide(257, PptDeck.SlideAtom(0, PptDeck.MasterId, 7, PptDeck.SlideCenterTitle, PptDeck.SlideSubTitle));

        using Presentation presentation = deck.Load();

        Assert.AreSame(presentation.Masters[0].Layouts[1], presentation.Slides[0].Layout);
        Assert.AreSame(presentation.Masters[0].Layouts[0], presentation.Slides[1].Layout);
    }
}
