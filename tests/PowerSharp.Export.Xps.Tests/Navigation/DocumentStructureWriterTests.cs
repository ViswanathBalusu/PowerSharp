// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Navigation;

/// <summary>T28.09.03: the outline of the document structure part.</summary>
[TestClass]
public sealed class DocumentStructureWriterTests
{
    [TestMethod]
    [Requirement("FR-XPS-093")]
    public void SaveAsXps_WithoutSections_HasOneEntryPerSlideAtLevelOne()
    {
        using Presentation deck = XpsTestPackage.Deck(2);

        (_, Dictionary<string, byte[]> parts) = XpsNavigationDeck.Export(deck);

        CollectionAssert.AreEqual(
            new[]
            {
                "1 Slide 1 ../FixedDocument.fdoc#Slide" + deck.Slides[0].Id,
                "1 Slide 2 ../FixedDocument.fdoc#Slide" + deck.Slides[1].Id,
            },
            Entries(XpsNavigationDeck.Outline(parts)));
    }

    [TestMethod]
    [Requirement("FR-XPS-093")]
    public void SaveAsXps_WithSections_PutsTheSlidesAtLevelTwo()
    {
        using Presentation deck = XpsTestPackage.Deck(2);
        _ = deck.Sections.Add("Opening", deck.Slides[0]);

        (_, Dictionary<string, byte[]> parts) = XpsNavigationDeck.Export(deck);

        string first = " ../FixedDocument.fdoc#Slide" + deck.Slides[0].Id;
        CollectionAssert.AreEqual(
            new[] { "1 Opening" + first, "2 Slide 1" + first, "2 Slide 2 ../FixedDocument.fdoc#Slide" + deck.Slides[1].Id },
            Entries(XpsNavigationDeck.Outline(parts)));
    }

    [TestMethod]
    public void SaveAsXps_WithoutAnOutline_HasNoStructurePart()
    {
        using Presentation deck = XpsTestPackage.Deck(1);

        (_, Dictionary<string, byte[]> parts) = XpsNavigationDeck.Export(deck, new XpsExportOptions { Thumbnail = null, DocumentOutline = false });

        Assert.IsFalse(parts.ContainsKey("Documents/1/Structure/DocStructure.struct"));
    }

    private static string[] Entries(XElement[] entries)
    {
        return [.. entries.Select(static entry => entry.Attribute("OutlineLevel")!.Value + " " + entry.Attribute("Description")!.Value + " " + entry.Attribute("OutlineTarget")!.Value)];
    }
}
