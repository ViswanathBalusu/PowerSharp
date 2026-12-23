// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Tags;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>Links (T24.25.07, TR-SCN-015): every row of the table of spec 24 section 6.16 with its diagnostics, and the regions that the links cover.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-015")]
public sealed class LinkSuite
{
    [TestMethod]
    [Requirement("TR-SCN-001")]
    public void Group_MatchesItsSnapshots()
    {
        SuiteRunner.Run("links");
    }

    [TestMethod]
    [Requirement("FR-SCN-400")]
    public void Addresses_AreUrisAndMail()
    {
        AssertTargets(
            "Addresses",
            string.Empty,
            ("http", LinkTarget.ToUri("http://example.com/")),
            ("https", LinkTarget.ToUri("https://example.com/", "tip")),
            ("ftp", LinkTarget.ToUri("ftp://example.com/a")),
            ("file", LinkTarget.ToUri("file:///a/b.pdf")),
            ("mail", LinkTarget.ToEmail("a@example.com", "Hi there")),
            ("hlinkfile", LinkTarget.ToUri("docs/a.pdf")));
    }

    [TestMethod]
    [Requirement("FR-SCN-400")]
    public void Jumps_AreNamedActions()
    {
        AssertTargets(
            "Jumps",
            string.Empty,
            ("next", LinkTarget.ToAction(NamedAction.NextPage)),
            ("previous", LinkTarget.ToAction(NamedAction.PreviousPage)),
            ("first", LinkTarget.ToAction(NamedAction.FirstPage)),
            ("last", LinkTarget.ToAction(NamedAction.LastPage)),
            ("end", LinkTarget.ToAction(NamedAction.EndShow)),
            ("lastViewed", LinkTarget.ToAction(NamedAction.PreviousPage)));
    }

    /// <summary>The slide after the hidden one is the second page, or the third when hidden slides are part of the output. A slide that was
    /// removed has no page, and the deck has no link to it any more, so there is nothing to report.</summary>
    [TestMethod]
    [Requirement("FR-SCN-401")]
    public void Slides_ArePagesOfTheOutput()
    {
        AssertTargets("Slides", "PS2406", ("shown", LinkTarget.ToPage(1)));
        AssertTargets("Slides_HiddenIncluded", string.Empty, ("shown", LinkTarget.ToPage(2)), ("hidden", LinkTarget.ToPage(1)));
    }

    [TestMethod]
    [Requirement("FR-SCN-402")]
    public void UnsafeActions_AreDropped()
    {
        AssertTargets("Unsafe", "PS2407 PS2407 PS2407 PS2407");
        AssertTargets("Unsafe_ScriptsAllowed", "PS2407 PS2407 PS2407", ("script", LinkTarget.ToUri("javascript:alert(1)")));
    }

    [TestMethod]
    [Requirement("FR-SCN-402")]
    public void ActionsWithoutTarget_AreNoLinks()
    {
        AssertTargets("WithoutTarget", string.Empty);
    }

    /// <summary>
    /// The text comes before its shape and the group before its child. The lines are 24 points high and start at the insets of 7.2 and 3.6. The turned box of 100 by 50 about
    /// (250, 75) has its top left corner at (275, 25).
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-147")]
    [Requirement("FR-SCN-400")]
    public void Regions_CoverLinesAndOutlines()
    {
        using SuitePage page = SuiteRunner.Open("links", "Regions");
        IReadOnlyList<(string Name, LinkRegion Region)> links = page.Links;

        Assert.AreEqual("text text text turned group child", string.Join(' ', links.Select(static link => link.Name)));
        Assert.AreEqual("FirstPage FirstPage LastPage EndShow PreviousPage NextPage", string.Join(' ', links.Select(static link => link.Region.Target.Action)));
        Assert.AreSame(links[0].Region.Target, links[1].Region.Target);
        for (int line = 0; line < 2; line++)
        {
            LinkQuad quad = links[line].Region.GetQuads().Single();
            Assert.AreEqual(57.2, quad.TopLeft.X, 0.01);
            Assert.AreEqual(53.6 + (24 * line), quad.TopLeft.Y, 0.01);
            Assert.AreEqual(77.6 + (24 * line), quad.BottomLeft.Y, 0.01);
        }

        Assert.AreEqual(new LinkQuad(new(50, 50), new(150, 50), new(150, 110), new(50, 110)), links[2].Region.GetQuads().Single());
        LinkQuad turned = links[3].Region.GetQuads().Single();
        Assert.AreEqual(275, turned.TopLeft.X, 0.01);
        Assert.AreEqual(25, turned.TopLeft.Y, 0.01);
        Assert.AreEqual(225, turned.BottomRight.X, 0.01);
        Assert.AreEqual(125, turned.BottomRight.Y, 0.01);
        Assert.AreEqual(new LinkQuad(new(350, 50), new(450, 50), new(450, 100), new(350, 100)), links[5].Region.GetQuads().Single());
    }

    [TestMethod]
    [Requirement("FR-SCN-400")]
    public void WithoutEmitLinks_ThereAreNone()
    {
        AssertTargets("Regions_NoLinks", string.Empty);
    }

    private static void AssertTargets(string fixture, string codes, params (string Name, LinkTarget Target)[] expected)
    {
        using SuitePage page = SuiteRunner.Open("links", fixture);

        CollectionAssert.AreEqual(expected, page.Links.Select(static link => (link.Name, link.Region.Target)).ToArray(), fixture);
        Assert.AreEqual(codes, page.Codes, fixture);
    }
}
