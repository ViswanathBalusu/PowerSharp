// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Navigation;

/// <summary>T28.09.01: links as transparent paths.</summary>
[TestClass]
public sealed class XpsLinkWriterTests
{
    [TestMethod]
    [Requirement("FR-XPS-090")]
    [Requirement("FR-XPS-091")]
    public void SaveAsXps_WritesUrisAsTransparentPathsAndDropsScripts()
    {
        using Presentation deck = XpsTestPackage.Deck(1);
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        shapes.AddTextBox(XpsNavigationDeck.Box(0), "Web").ClickAction = Hyperlink.ToUrl("https://example.org/a b/\u00e9");
        shapes.AddTextBox(XpsNavigationDeck.Box(1), "Mail").ClickAction = Hyperlink.ToUrl("mailto:ada@example.org");
        shapes.AddTextBox(XpsNavigationDeck.Box(2), "Bad").ClickAction = Hyperlink.ToUrl("javascript:alert(1)", allowUnsafeScheme: true);

        (XpsExportResult result, Dictionary<string, byte[]> parts) = XpsNavigationDeck.Export(deck);

        string[] links = XpsNavigationDeck.Links(parts, 1);
        CollectionAssert.Contains(links, "https://example.org/a%20b/%C3%A9");
        CollectionAssert.Contains(links, "mailto:ada@example.org");
        Assert.IsFalse(links.Any(static link => link.StartsWith("javascript", StringComparison.OrdinalIgnoreCase)));
        Assert.IsTrue(result.Summary.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2804"));
        Assert.Contains("Fill=\"#00FFFFFF\"", System.Text.Encoding.UTF8.GetString(parts["Documents/1/Pages/1.fpage"]));
    }
}
