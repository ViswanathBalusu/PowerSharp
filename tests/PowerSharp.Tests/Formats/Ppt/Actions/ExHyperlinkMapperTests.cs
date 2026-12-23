// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PowerSharp.Tests.Formats.Ppt.Actions;

/// <summary>Tests external hyperlinks and slide locations (T22.12.02, FR-PPT-191, FR-PPT-192, FR-PPT-196).</summary>
[TestClass]
public sealed class ExHyperlinkMapperTests
{
    private static readonly string[] s_unresolved = ["PS2223"];

    [TestMethod]
    [DataRow("https://example.com/a?b=1", "part", "https://example.com/a?b=1#part")]
    [DataRow("mailto:info@example.com", null, "mailto:info@example.com")]
    [DataRow("sub/page.html", null, "sub/page.html")]
    [DataRow(null, "part", "#part")]
    [DataRow("javascript:x", null, "javascript:x")]
    public void Map_Url(string? target, string? location, string expected)
    {
        using var deck = new ActionDeck();
        _ = deck.AddHyperlink(1, "name", target, location);

        Hyperlink link = deck.Map(ActionDeck.Info(4, hyperlink: 1, kind: 8))!;

        Assert.AreEqual(expected, link.Url);
        Assert.IsNull(link.Tooltip, "PowerPoint shows the friendly name nowhere; the screen tip has its own record.");
    }

    [TestMethod]
    public void Map_ScreenTip_ComesFromThePP9Extension()
    {
        using var deck = new ActionDeck();
        _ = deck.AddHyperlink(1, "name", "https://example.com/", null, screenTip: "A tip").AddHyperlink(2, "name", "https://example.com/", null);

        Assert.AreEqual("A tip", deck.Map(ActionDeck.Info(4, hyperlink: 1, kind: 8))!.Tooltip);
        Assert.IsNull(deck.Map(ActionDeck.Info(4, hyperlink: 2, kind: 8))!.Tooltip);
    }

    [TestMethod]
    [DataRow("257,2,Two", 1, DisplayName = "identifier and number")]
    [DataRow("257,1,Two", 1, DisplayName = "the identifier wins")]
    [DataRow("999,1,One, with a comma", 0, DisplayName = "unknown identifier, number")]
    [DataRow(",2,", 1, DisplayName = "no identifier")]
    [DataRow("257", 1, DisplayName = "identifier only")]
    public void Map_SlideLocation(string location, int expected)
    {
        using var deck = new ActionDeck();
        _ = deck.AddHyperlink(1, "name", null, location);

        Assert.AreSame(deck.Slides[expected], deck.Map(ActionDeck.Info(4, hyperlink: 1, kind: 7))!.TargetSlide);
        Assert.IsEmpty(deck.Codes);
    }

    [TestMethod]
    [DataRow("999,9,Nowhere")]
    [DataRow("999,-1,Nowhere")]
    [DataRow("99999999999,99999999999,Nowhere")]
    [DataRow("Two")]
    [DataRow("")]
    [DataRow(null)]
    public void Map_UnresolvableLocation_ReportsPS2223(string? location)
    {
        using var deck = new ActionDeck();
        _ = deck.AddHyperlink(1, "name", null, location);

        Assert.IsNull(deck.Map(ActionDeck.Info(4, hyperlink: 1, kind: 7)));
        CollectionAssert.AreEqual(s_unresolved, deck.Codes);
    }

    [TestMethod]
    public void Map_UnknownExternalHyperlink_ReportsPS2223()
    {
        using var deck = new ActionDeck();

        Assert.IsNull(deck.Map(ActionDeck.Info(4, hyperlink: 7, kind: 8)));
        CollectionAssert.AreEqual(s_unresolved, deck.Codes);
    }

    [TestMethod]
    [DataRow(@"\\server\share\other.pptx", "257,2,Second title", @"file:///\\server\share\other.pptx#257,2,Second title", 2)]
    [DataRow(@"C:\decks\other.ppt", null, @"file:///C:\decks\other.ppt", 1)]
    [DataRow("other.ppt", "300,0,", "other.ppt#300,0,", 1)]
    public void Map_OtherPresentation(string target, string? location, string path, int slide)
    {
        using var deck = new ActionDeck();
        _ = deck.AddHyperlink(1, "name", target, location);

        Hyperlink link = deck.Map(ActionDeck.Info(4, hyperlink: 1, kind: 9))!;

        Assert.AreEqual(HyperlinkActionType.OpenPresentation, link.ActionType);
        Assert.AreEqual(path, link.Path);
        Assert.AreEqual(slide, link.SlideIndexInTarget);
    }

    [TestMethod]
    public void Map_OtherFile()
    {
        using var deck = new ActionDeck();
        _ = deck.AddHyperlink(1, "name", @"\\server\share\notes.txt", null);

        Hyperlink link = deck.Map(ActionDeck.Info(4, hyperlink: 1, kind: 10))!;

        Assert.AreEqual(HyperlinkActionType.OpenFile, link.ActionType);
        Assert.AreEqual(@"file:///\\server\share\notes.txt", link.Path);
    }

    [TestMethod]
    public void Map_NamedShow_ReturnsWhenTheExtensionSaysSo()
    {
        using var deck = new ActionDeck();
        _ = deck.AddHyperlink(1, "name", null, "Short", flags: 6).AddHyperlink(2, "name", null, "Short").AddHyperlink(3, "name", null, "Gone");

        Hyperlink back = deck.Map(ActionDeck.Info(4, hyperlink: 1, kind: 6))!;

        Assert.AreSame(deck.Show, back.TargetCustomShow);
        Assert.IsTrue(back.ReturnAfterCustomShow);
        Assert.IsFalse(deck.Map(ActionDeck.Info(4, hyperlink: 2, kind: 6))!.ReturnAfterCustomShow);
        Assert.IsNull(deck.Map(ActionDeck.Info(4, hyperlink: 3, kind: 6)));
        CollectionAssert.AreEqual(s_unresolved, deck.Codes);
    }
}
