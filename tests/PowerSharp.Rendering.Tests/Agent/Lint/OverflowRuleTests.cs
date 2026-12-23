// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-052")]
public sealed class OverflowRuleTests
{
    private const string Words = "aaaa aaaa aaaa aaaa aaaa aaaa aaaa aaaa";

    [TestMethod]
    public void TextThatFits_IsNoFinding()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa aaaa");

        Assert.IsEmpty(deck.Findings("PSL3820"));
    }

    [TestMethod]
    public void ALineTooMany_SuggestsNormalAutofit()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box(Words);

        LintFinding finding = deck.FixAndRecheck("PSL3820");

        Assert.AreEqual(AutofitModeJson.Normal, ((SetAutofitOperation)finding.SuggestedOps.Single()).Mode);
    }

    [TestMethod]
    public void WithAutofitAlready_ASmallerSizeIsSuggested()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box(Words);
        box.TextBody!.Properties.Autofit = new Autofit.Normal(null, null);

        // As loaded from a file whose stored scale is too large: nothing is fitted again until the text changes.
        box.TextBody.MarkLayoutClean();

        LintFinding finding = deck.FixAndRecheck("PSL3820");

        Assert.IsTrue(((FormatTextOperation)finding.SuggestedOps.Single()).Format.Size is >= 12 and < 20);
    }

    [TestMethod]
    public void ParagraphsThatNoSizeFits_GoToACopyOfTheSlide()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box(string.Join('\n', Enumerable.Repeat("aaaa", 8)), height: 84, size: 14);

        LintFinding finding = deck.FixAndRecheck("PSL3820");

        Assert.IsInstanceOfType<DuplicateSlideOperation>(finding.SuggestedOps[0]);
        Assert.HasCount(2, deck.Presentation.Slides);
    }

    [TestMethod]
    public void OneParagraphThatNoSizeFits_GrowsTheBox()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box(string.Join(' ', Enumerable.Repeat("aaaa", 24)));

        LintFinding finding = deck.FixAndRecheck("PSL3820");

        Assert.IsInstanceOfType<SetBoundsOperation>(finding.SuggestedOps.Single());
    }
}
