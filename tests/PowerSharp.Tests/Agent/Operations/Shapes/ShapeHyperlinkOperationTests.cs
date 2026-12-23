// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Hyperlinks;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Shapes;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of setHyperlink (T09.15.02).</summary>
[TestClass]
[Requirement("FR-TXT-436")]
public sealed class ShapeHyperlinkOperationTests
{
    private static SetHyperlinkOperation Link(string target, HyperlinkSpec? link, HyperlinkEvent at = HyperlinkEvent.Click)
    {
        return new SetHyperlinkOperation { Target = target, Event = at, Link = link };
    }

    [TestMethod]
    public void ClickAndHover_AreSetAndClearedSeparately()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();
        string target = ShapeOps.Ref(a);

        _ = ShapeOps.Kit.Apply(
            deck.Presentation,
            Link(target, new HyperlinkSpec { Url = "https://example.com" }) with { Tooltip = "Site", HighlightClick = true },
            Link(target, new HyperlinkSpec { Action = HyperlinkKind.LastViewed }, HyperlinkEvent.Hover)).Applied();

        Assert.AreEqual(Hyperlink.ToUrl("https://example.com") with { Tooltip = "Site", HighlightClick = true }, a.ClickAction);
        Assert.AreEqual(Hyperlink.LastViewedSlide, a.HoverAction);

        _ = ShapeOps.Kit.Apply(deck.Presentation, Link(target, null)).Applied();

        Assert.IsNull(a.ClickAction);
        Assert.AreEqual(Hyperlink.LastViewedSlide, a.HoverAction);
    }

    [TestMethod]
    public void SlideJump_TakesTheRefOfTheSlide()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();

        _ = ShapeOps.Kit.Apply(deck.Presentation, Link(ShapeOps.Ref(a), new HyperlinkSpec { Slide = ElementRef.Of(deck.Slide).ToString() })).Applied();

        Assert.AreSame(deck.Slide, a.ClickAction!.TargetSlide);
    }

    [TestMethod]
    public void WrongLinks_AreRejectedWithTheirCodes()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();
        string target = ShapeOps.Ref(a);

        Assert.AreEqual("PSA0723", ShapeOps.SingleError(deck, Link(target, new HyperlinkSpec { Url = "javascript:alert(1)" })).Code);
        Assert.AreEqual("PSA0724", ShapeOps.SingleError(deck, Link(target, new HyperlinkSpec { Slide = "slide:999" })).Code);
        Assert.AreEqual("PSA0725", ShapeOps.SingleError(deck, Link(target, new HyperlinkSpec())).Code);
        Assert.AreEqual("PSA0725", ShapeOps.SingleError(deck, Link(target, new HyperlinkSpec { Url = "https://a.example", Action = HyperlinkKind.EndShow })).Code);
        Assert.AreEqual("PSA0725", ShapeOps.SingleError(deck, Link(target, null) with { Tooltip = "x" }).Code);
        Assert.IsNull(a.ClickAction);
    }

    [TestMethod]
    public void TextRange_IsSplitAndKeepsItsOtherLink()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();
        a.EnsureTextBody().SetText("Read more here");
        Hyperlink hover = Hyperlink.NextSlide;
        a.TextBody!.Paragraphs[0].GetRange(0, 14).SetHyperlink(null, hover);
        string target = ShapeOps.Ref(a) + "/text/para:0@5..9";

        _ = ShapeOps.Kit.Apply(deck.Presentation, Link(target, new HyperlinkSpec { Url = "https://example.com" })).Applied();

        Run[] runs = [.. a.TextBody!.Paragraphs[0].Items.OfType<Run>()];
        Assert.AreEqual("Read |more| here", string.Join("|", runs.Select(static run => run.Text)));
        Assert.IsNull(runs[0].Properties.ClickHyperlink);
        Assert.AreEqual(Hyperlink.ToUrl("https://example.com"), runs[1].Properties.ClickHyperlink);
        Assert.IsTrue(runs.All(run => run.Properties.HoverHyperlink == hover));
        Assert.IsNull(a.ClickAction);
    }

    [TestMethod]
    public void DryRunUndoAndRollback_Hold()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();
        _ = ShapeOps.Kit.Apply(deck.Presentation, Link(ShapeOps.Ref(a), new HyperlinkSpec { Action = HyperlinkKind.NextSlide })).Applied();
        Assert.AreEqual(Hyperlink.NextSlide, a.ClickAction);

        Assert.IsNotNull(deck.Presentation.History!.Undo());

        Assert.IsNull(a.ClickAction);
    }
}
