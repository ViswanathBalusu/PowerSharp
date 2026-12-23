// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Navigation;

/// <summary>T28.09.02: slide jumps and the names of link targets.</summary>
[TestClass]
public sealed class XpsLinkTargetsTests
{
    [TestMethod]
    [Requirement("FR-XPS-092")]
    public void SaveAsXps_ResolvesSlideJumpsAndShowActions()
    {
        using Presentation deck = Linked();

        (XpsExportResult result, Dictionary<string, byte[]> parts) = XpsNavigationDeck.Export(deck);

        string[] names = [.. deck.Slides.Select(static slide => "Slide" + slide.Id)];
        CollectionAssert.AreEqual(names, XpsNavigationDeck.LinkTargets(parts));
        CollectionAssert.AreEquivalent(
            new[] { "../FixedDocument.fdoc#" + names[2], "../FixedDocument.fdoc#" + names[1] },
            XpsNavigationDeck.Links(parts, 1));
        Assert.Contains("Name=\"" + names[0] + "\"", System.Text.Encoding.UTF8.GetString(parts["Documents/1/Pages/1.fpage"]));
        Assert.IsTrue(result.Summary.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2805"));
    }

    [TestMethod]
    public void SaveAsXps_LinksToASlideThatIsNotExported_AreDropped()
    {
        using Presentation deck = Linked();

        (XpsExportResult result, Dictionary<string, byte[]> parts) = XpsNavigationDeck.Export(deck, new XpsExportOptions { Thumbnail = null, Pages = ExportPageSelection.FromPositions(1, 2) });

        Assert.HasCount(1, XpsNavigationDeck.Links(parts, 1));
        Assert.IsTrue(result.Summary.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2805"));
    }

    [TestMethod]
    [Requirement("FR-XPS-095")]
    public void SaveAsXps_Notes_NameEachSlideOnce()
    {
        using Presentation deck = Linked();

        (_, Dictionary<string, byte[]> parts) = XpsNavigationDeck.Export(deck, new XpsExportOptions { Thumbnail = null, Layout = new NotesPageLayout() });

        string[] targets = XpsNavigationDeck.LinkTargets(parts);
        Assert.HasCount(3, targets);
        Assert.HasCount(3, targets.Distinct().ToArray());
    }

    [TestMethod]
    [Requirement("FR-XPS-095")]
    public void SaveAsXps_Handout_NamesTheFurtherSlidesOfAPage()
    {
        using Presentation deck = Linked();

        (_, Dictionary<string, byte[]> parts) = XpsNavigationDeck.Export(deck, new XpsExportOptions { Thumbnail = null, Layout = new HandoutPageLayout { Kind = HandoutKind.Three } });

        Assert.HasCount(3, XpsNavigationDeck.LinkTargets(parts));
        string page = System.Text.Encoding.UTF8.GetString(parts["Documents/1/Pages/1.fpage"]);
        foreach (Slide slide in deck.Slides)
        {
            Assert.Contains("Name=\"Slide" + slide.Id + "\"", page);
        }
    }

    private static Presentation Linked()
    {
        Presentation deck = XpsTestPackage.Deck(3);
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        shapes.AddTextBox(XpsNavigationDeck.Box(0), "Last").ClickAction = Hyperlink.ToSlide(deck.Slides[2]);
        shapes.AddTextBox(XpsNavigationDeck.Box(1), "Next").ClickAction = Hyperlink.NextSlide;
        shapes.AddTextBox(XpsNavigationDeck.Box(2), "End").ClickAction = Hyperlink.EndShow;
        return deck;
    }
}
