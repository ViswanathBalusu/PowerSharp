// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.RoundTrip;

/// <summary>Content masters and layouts in records (T22.13.03, FR-PPT-068, FR-PPT-283, FR-PPT-284).</summary>
[TestClass]
public sealed class ContentMasterReaderTests
{
    private const uint ContentMasterId = 0x80000010;

    // The number that the record of the first master and those of its layouts share.
    private const uint Original = 1;

    [TestMethod]
    [DataRow("ppt-round-trip", 2)]
    [DataRow("ppt-links", 1)]
    public void Load_DeckOfPowerPoint_HasTheLayoutsOfItsConversion(string name, int masters)
    {
        using Presentation actual = PptCorpus.Load(name);
        using Presentation expected = PptCorpus.Load(name + "-converted");

        // PowerPoint made both decks with the eleven layouts of the Office theme and one of the test.
        Assert.HasCount(masters, actual.Masters);
        for (int i = 0; i < masters; i++)
        {
            Assert.HasCount(12, actual.Masters[i].Layouts);
            PptText.AssertSequence([.. actual.Masters[i].Layouts.Select(Describe)], [.. expected.Masters[i].Layouts.Select(Describe)]);
        }

        Assert.HasCount(expected.Slides.Count, actual.Slides);
        for (int i = 0; i < expected.Slides.Count; i++)
        {
            Assert.AreEqual(Place(expected, expected.Slides[i].Layout), Place(actual, actual.Slides[i].Layout), "Slide " + (i + 1));
            PptText.AssertSequence(
                [.. actual.Slides[i].Shapes.Shapes.Select(static shape => shape.Placeholder?.Index)],
                [.. expected.Slides[i].Shapes.Shapes.Select(static shape => shape.Placeholder?.Index)]);
        }
    }

    [TestMethod]
    public void Load_ContentMaster_IsTheLayoutOfItsMaster()
    {
        PptDeck deck = Deck();
        deck.AddMaster(
            ContentMasterId,
            PptDeck.Drawing(
                PptDeck.Shape(5121, 288, 173, 5472, 893, PptDeck.MasterTitle, 0),
                PptDeck.Shape(5122, 288, 1008, 5472, 3859, PptDeck.MasterBody, 1),
                PptDeck.Shape(5123, 100, 3934, 1632, 4234, PptDeck.MasterDate, 2, 2),
                PptDeck.Shape(5124, 10, 20, 30, 40)),
            RoundTripPackages.Layout(2, "Second"),
            RoundTripPackages.Number32(0x041D, Original));
        deck.AddSlide(256, PptDeck.SlideAtom(1, ContentMasterId, 7, PptDeck.Title, PptDeck.Body), null, SlideShapes());

        using Presentation presentation = deck.Load();

        SlideMaster master = presentation.Masters.Single();
        PptText.AssertSequence([.. master.Layouts.Select(static layout => layout.Name)], "First", "Second", "Third");
        SlideLayout second = master.Layouts[1];
        Assert.AreSame(second, presentation.Slides[0].Layout);
        PptText.AssertSequence(
            [.. second.Shapes.Shapes.Select(static shape => shape.Placeholder?.Type)], PlaceholderType.Title, PlaceholderType.Object, PlaceholderType.DateTime, null);
        Assert.AreEqual(10u, second.Shapes.Shapes[2].Placeholder!.Value.Index);
        Assert.AreEqual(1u, presentation.Slides[0].Shapes.Shapes[1].Placeholder!.Value.Index, "The body of the slide fills the content placeholder.");
    }

    [TestMethod]
    public void Load_LayoutInRecord_HasTheHeaderAndFooterItemsOfItsMaster()
    {
        PptDeck deck = Deck();
        deck.AddSlide(256, PptDeck.SlideAtom(1, PptDeck.MasterId, 7, PptDeck.Title, PptDeck.Body), null, SlideShapes(), RoundTripPackages.LayoutLink(Original, 3));

        using Presentation presentation = deck.Load();

        SlideLayout third = presentation.Masters.Single().Layouts[1];
        Assert.AreEqual("Third", third.Name);
        Assert.AreSame(third, presentation.Slides[0].Layout);
        PptText.AssertSequence(
            [.. third.Shapes.Shapes.Select(static shape => shape.Placeholder!.Value.Type)],
            PlaceholderType.Title,
            PlaceholderType.Object,
            PlaceholderType.Object,
            PlaceholderType.DateTime,
            PlaceholderType.Footer,
            PlaceholderType.SlideNumber);
        PptText.AssertSequence(
            [.. third.Shapes.Shapes.Skip(3).Select(static shape => shape.Placeholder!.Value.Index)], 15u, 16u, 17u);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Load_ContentMasterThatCannotJoin_StaysAMaster(bool isDamaged)
    {
        PptDeck deck = Deck();
        deck.AddMaster(
            ContentMasterId,
            isDamaged ? PptRecords.Atom(0x041E, [1, 2, 3], 2) : RoundTripPackages.Layout(2, "Second"),
            RoundTripPackages.Number32(0x041D, isDamaged ? Original : 99));
        deck.AddSlide(256, PptDeck.SlideAtom(1, ContentMasterId, 7, PptDeck.Title, PptDeck.Body), null, SlideShapes());

        using Presentation presentation = deck.Load();

        Assert.HasCount(2, presentation.Masters);
        Assert.AreSame(presentation.Masters[1], presentation.Slides[0].Layout!.Master);
        Assert.AreEqual(isDamaged, deck.Codes.Contains("PS2212"));
    }

    [TestMethod]
    public void Load_MoreLayoutsThanAllowed_Throws()
    {
        PptDeck deck = Deck();

        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => deck.Load(new LoadOptions { Limits = ResourceLimits.Server with { MaxLayoutsPerMaster = 1 } }));

        Assert.AreEqual(LimitIds.MaxLayoutsPerMaster, error.LimitId);
    }

    // PowerPoint writes the layouts of a master backwards.
    private static PptDeck Deck()
    {
        return new PptDeck(
            RoundTripPackages.Number32(0x041C, Original),
            RoundTripPackages.Layout(3, "Third", RoundTripPackages.Placeholder(4, "Content 3", "idx=\"14\"")),
            RoundTripPackages.Layout(1, "First"));
    }

    private static byte[] SlideShapes()
    {
        return PptDeck.Drawing(
            PptDeck.Shape(2049, 288, 173, 5472, 893, PptDeck.Title, -1, 0, [PptText.Header(0), PptText.Bytes("Title")]),
            PptDeck.Shape(2050, 288, 1008, 5472, 3859, PptDeck.Body, -1, 0, [PptText.Header(1), PptText.Bytes("Body")]));
    }

    // PowerPoint numbers the shapes that only the binary records have with the lowest free numbers, so the number at the end of their names is another one.
    private static string Describe(SlideLayout layout)
    {
        return layout.Name + ": " + string.Join(", ", layout.Shapes.Shapes.Select(static shape => (shape.Placeholder is null ? shape.Name.TrimEnd("0123456789".ToCharArray()) : shape.Name) + " " + shape.Placeholder?.Type + " " + shape.Placeholder?.Index));
    }

    private static (int Master, string? Name) Place(Presentation presentation, SlideLayout? layout)
    {
        for (int i = 0; i < presentation.Masters.Count; i++)
        {
            if (ReferenceEquals(presentation.Masters[i], layout?.Master))
            {
                return (i, layout!.Name);
            }
        }

        return (-1, null);
    }
}
