// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.RichText.Effective;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;

/// <summary>The format painter (T11.11.03, spec 11 FR-TXT-243).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-243")]
public sealed class CopyFormatTests
{
    [TestMethod]
    public void SameBody_ReplacesTheDeclaredFormatting_AndSplitsTheTarget()
    {
        using Presentation deck = LoadDeck(P(R("ab", "b=\"1\" sz=\"2000\""), R("cdef", "i=\"1\"")));
        TextBody body = BodyOf(deck);

        body.GetRange(3, 2).CopyFormatFrom(body.GetRange(0, 2));

        Assert.AreEqual("ab|c|de|f", string.Join('|', body.Paragraphs[0].Runs.Select(static run => run.Text)));
        RunProperties painted = body.Paragraphs[0].Runs.ElementAt(2).Properties;
        Assert.IsTrue(painted.Bold);
        Assert.IsNull(painted.Italic);
        Assert.AreEqual(Length.FromPoints(20), painted.Size);
        Assert.IsTrue(body.Paragraphs[0].Runs.ElementAt(3).Properties.Italic);
    }

    [TestMethod]
    public void CrossShape_WithParagraph_CopiesBothAndKeepsTheLinkOfTheTarget()
    {
        var deck = new TextDeck();
        TextBody source = TextDeck.Add(deck.Slide, text: "src").TextBody!;
        TextBody target = TextDeck.Add(deck.Slide, text: "tgt").TextBody!;
        source.Paragraphs[0].Properties.Alignment = TextAlignment.Center;
        source.Paragraphs[0].Properties.Bullet = new Bullet.Character("-");
        TextDeck.SetFill(((Run)source.Paragraphs[0].Items[0]).Properties, TextDeck.Solid("FF0000"));
        var link = Hyperlink.ToUrl("https://example.com/");
        ((Run)target.Paragraphs[0].Items[0]).Properties.ClickHyperlink = link;

        target.GetRange(0, 3).CopyFormatFrom(source.GetRange(0, 3), includeParagraph: true);

        Assert.AreEqual(TextAlignment.Center, target.Paragraphs[0].Properties.Alignment);
        Assert.AreEqual(new Bullet.Character("-"), target.Paragraphs[0].Properties.Bullet);
        var run = (Run)target.Paragraphs[0].Items[0];
        Assert.AreEqual(link, run.Properties.ClickHyperlink);
        Assert.AreEqual(PowerSharp.Formatting.Fill.Solid(PowerSharp.Primitives.Colors.ColorSpec.FromHex("FF0000")), run.Properties.Fill);
    }

    [TestMethod]
    public void CrossSlide_CopiesAndAnEmptyTargetChangesNoRun()
    {
        var deck = new TextDeck();
        var second = new Slide(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(second);
        deck.Presentation.Slides.AttachLast(second);
        TextBody source = TextDeck.Add(deck.Slide, text: "src").TextBody!;
        TextBody target = TextDeck.Add(second, text: "tgt").TextBody!;
        ((Run)source.Paragraphs[0].Items[0]).Properties.Italic = true;

        target.GetRange(1, 0).CopyFormatFrom(source.GetRange(0, 3));
        Assert.IsNull(((Run)target.Paragraphs[0].Items[0]).Properties.Italic);

        target.GetRange(0, 3).CopyFormatFrom(source.GetRange(1, 1));
        Assert.IsTrue(((Run)target.Paragraphs[0].Items[0]).Properties.Italic);
        Assert.HasCount(1, target.Paragraphs[0].Items);
    }
}
