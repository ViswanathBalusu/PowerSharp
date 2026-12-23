// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.Slides;

/// <summary>The handout master (T22.05.03, FR-PPT-073).</summary>
[TestClass]
public sealed class HandoutReaderTests
{
    [TestMethod]
    public void Load_HandoutMaster_HasPlaceholdersAndDecoration()
    {
        var deck = new PptDeck();
        deck.SetHandoutMaster(
            PptDeck.Scheme(0xFFFFFF, 0, 1, 2, 3, 4, 5, 6),
            PptDeck.Drawing(
                PptDeck.Shape(5122, 0, 0, 1872, 288, 0x0A, 0, 2, [PptText.Header(4), PptText.Bytes("*"), PptDeck.Meta(0x0FF9, 0)]),
                PptDeck.Shape(5123, 2448, 0, 4320, 288, PptDeck.MasterDate, 1, 2),
                PptDeck.Shape(5124, 0, 5472, 1872, 5760, PptDeck.MasterFooter, 2, 2),
                PptDeck.Shape(5125, 2448, 5472, 4320, 5760, PptDeck.MasterSlideNumber, 3, 2),
                PptDeck.Shape(5126, 100, 100, 200, 200)));

        using Presentation presentation = deck.Load();

        Shape[] shapes = [.. presentation.HandoutMaster!.Shapes.Shapes];
        PptText.AssertSequence(
            [.. shapes.Select(static s => s.Placeholder?.Type)],
            PlaceholderType.Header,
            PlaceholderType.DateTime,
            PlaceholderType.Footer,
            PlaceholderType.SlideNumber,
            null);
    }

    [TestMethod]
    public void Load_WithoutHandoutMaster_HasNone()
    {
        using Presentation presentation = new PptDeck().Load();

        Assert.IsNull(presentation.HandoutMaster);
    }
}
