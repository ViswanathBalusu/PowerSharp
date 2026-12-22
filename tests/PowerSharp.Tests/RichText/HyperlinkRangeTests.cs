// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;
/// <summary>Hyperlinks on a range (T11.08.01, spec 11 FR-TXT-190 and FR-TXT-191).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-190")]
[Requirement("FR-TXT-191")]
public sealed class HyperlinkRangeTests
{
    private const string Field = "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:t>7</a:t></a:fld>";

    [TestMethod]
    [DataRow(0, 5, "abcde{l|h}")]
    [DataRow(0, 2, "ab{l|h}cde.")]
    [DataRow(1, 3, "a.bcd{l|h}e.")]
    [DataRow(3, 2, "abc.de{l|h}")]
    [DataRow(2, 0, "abcde.")]
    public void SetHyperlink_InsideOneRun_SplitsItAtTheEnds(int start, int length, string expected)
    {
        TextBody body = Read(P(R("abcde", "b=\"1\"")));

        body.GetRange(start, length).SetHyperlink(Link("l"), Link("h"));

        Assert.AreEqual(expected, Links(body));
        Assert.AreEqual("abcde", AgentText.GetText(body));
        Assert.IsTrue(body.Paragraphs[0].Items.All(static item => item is Run { Properties.Bold: true }));
    }

    [TestMethod]
    public void SetHyperlink_AcrossThreeRuns_KeepsTheirOtherFormats()
    {
        TextBody body = Read(P(R("ab", "b=\"1\""), R("cd"), R("ef", "i=\"1\"")));

        body.GetRange(1, 4).SetHyperlink(Link("l"));

        Assert.AreEqual("a.b{l|}cd{l|}e{l|}f.", Links(body));
        Assert.IsTrue(((Run)body.Paragraphs[0].Items[1]).Properties.Bold);
        Assert.IsTrue(((Run)body.Paragraphs[0].Items[3]).Properties.Italic);
    }

    [TestMethod]
    public void SetHyperlink_AcrossAFieldABreakAndParagraphs_LinksRunsAndFields()
    {
        TextBody body = Read(P(R("ab"), Field, "<a:br/>", R("cd"), "<a:endParaRPr sz=\"1100\"/>") + P() + P(R("ef")));

        body.GetRange(1, 8).SetHyperlink(Link("l"));

        Assert.AreEqual("a.b{l|}#7{l|}/.cd{l|}\n\ne{l|}f.", Links(body));
        Assert.IsTrue(body.Paragraphs.All(static paragraph => paragraph.EndProperties.ClickHyperlink is null));
    }

    [TestMethod]
    public void SetHyperlink_Null_RemovesBothLinks()
    {
        TextBody body = Read(P(R("abcd"), Field));
        body.GetRange(0, 5).SetHyperlink(Link("l"), Link("h"));

        body.GetRange(2, 3).SetHyperlink(null);

        Assert.AreEqual("ab{l|h}cd.#7.", Links(body));
    }

    [TestMethod]
    public void SetHyperlink_ThatTheRunHas_SplitsNothing()
    {
        TextBody body = Read(P(R("abcd")));
        body.GetRange(0, 4).SetHyperlink(Link("l"));

        body.GetRange(1, 2).SetHyperlink(Link("l"));

        Assert.AreEqual("abcd{l|}", Links(body));
    }

    [TestMethod]
    public void SetHyperlink_OnALoadedDeck_IsSaved()
    {
        using Presentation deck = LoadDeck(P(R("abcde", "b=\"1\"")));

        BodyOf(deck).GetRange(1, 2).SetHyperlink(Link("l"), Link("h"));

        using Presentation saved = SaveAndLoad(deck);
        Assert.AreEqual("a.bc{l|h}de.", Links(BodyOf(saved)));
        Assert.AreEqual(Link("l"), ((Run)BodyOf(saved).Paragraphs[0].Items[1]).Properties.ClickHyperlink);
    }

    [TestMethod]
    [Requirement("FR-TXT-192")]
    public void GetHyperlinkRanges_MergesEqualNeighbors_AndKeepsDifferentOnesApart()
    {
        TextBody body = Read(P(R("see ")) + P(R("ab", "b=\"1\""), R("cd"), R("ef"), R(" g")));
        body.GetRange(5, 4).SetHyperlink(Link("l"));
        body.GetRange(9, 2).SetHyperlink(Link("m"));

        IReadOnlyList<HyperlinkRange> links = body.Paragraphs[1].GetHyperlinkRanges();

        Assert.AreEqual("abcd:5..9:l, ef:9..11:m", string.Join(", ", links.Select(static link => link.Text + ":" + link.Range + ":" + link.Click!.Tooltip)));
        Assert.IsEmpty(body.Paragraphs[0].GetHyperlinkRanges());
    }

    [TestMethod]
    [Requirement("FR-TXT-193")]
    public void GetHyperlinkRanges_ComparesTargets_NotRelationships()
    {
        TextBody body = Read(P(R("ab"), R("cd")));
        var first = (Run)body.Paragraphs[0].Items[0];
        var second = (Run)body.Paragraphs[0].Items[1];
        first.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/a");
        second.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/a");

        Assert.AreEqual("abcd", body.Paragraphs[0].GetHyperlinkRanges().Single().Text);

        second.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/a") with { Tooltip = "other" };
        Assert.HasCount(2, body.Paragraphs[0].GetHyperlinkRanges());
    }
}
