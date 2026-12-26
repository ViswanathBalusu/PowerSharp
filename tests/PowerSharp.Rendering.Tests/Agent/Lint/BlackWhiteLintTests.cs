// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Rendering;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>PSL2406 (T24.21.06): elements that a black-and-white page does not show.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-526")]
public sealed class BlackWhiteLintTests
{
    [TestMethod]
    [DataRow(BlackWhiteMode.Hidden, "The mode hidden leaves it out.")]
    [DataRow(BlackWhiteMode.White, "The mode white makes it white on white.")]
    public void AShapeThatAPageDoesNotShow_BecomesAutomatic(BlackWhiteMode mode, string message)
    {
        using var deck = new LayoutLintDeck();
        AutoShape shape = SceneLintRulesTests.Rectangle(deck, 100, 100, 100, 100);
        shape.Format.Line = new LineProperties(fill: LayoutLintDeck.Solid(0, 0, 0));
        shape.BlackWhiteMode = mode;

        LintFinding finding = deck.FixAndRecheck("PSL2406");

        Assert.AreEqual(ElementRef.Of(shape), finding.Ref);
        StringAssert.Contains(finding.Message, message, StringComparison.Ordinal);
        Assert.AreEqual(BlackWhiteMode.Automatic, shape.BlackWhiteMode);
    }

    /// <summary>A solid fill without a line gets an outline on such a page, so automatic shapes are seen with and without a line of their own.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnAutomaticShape_IsNotReported(bool hasLine)
    {
        using var deck = new LayoutLintDeck();
        AutoShape shape = SceneLintRulesTests.Rectangle(deck, 100, 100, 100, 100);
        if (hasLine)
        {
            shape.Format.Line = new LineProperties(fill: LayoutLintDeck.Solid(0, 0, 0));
        }

        Assert.IsEmpty(deck.Findings("PSL2406"));
    }

    /// <summary>Automatic leaves a gradient without a line white, so its gray is suggested.</summary>
    [TestMethod]
    public void AGradientWithoutALine_BecomesGray()
    {
        using var deck = new LayoutLintDeck();
        AutoShape shape = SceneLintRulesTests.Rectangle(deck, 100, 100, 100, 100);
        shape.Format.Fill = Fill.LinearGradient(Angle.Zero, new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(200, 0, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(0, 0, 100)));

        LintFinding finding = deck.FixAndRecheck("PSL2406");

        Assert.AreEqual(BlackWhiteMode.Gray, ((SetBlackWhiteModeOperation)finding.SuggestedOps.Single()).Mode);
    }

    /// <summary>White over something that is not white is seen, and white on white is not seen in color either.</summary>
    [TestMethod]
    public void WhiteThatIsSeen_AndWhatColorDoesNotShow_AreNotReported()
    {
        using var deck = new LayoutLintDeck();
        AutoShape panel = SceneLintRulesTests.Rectangle(deck, 50, 50, 300, 300);
        panel.BlackWhiteMode = BlackWhiteMode.Gray;
        AutoShape onPanel = SceneLintRulesTests.Rectangle(deck, 100, 100, 100, 100, 200, 0, 0);
        onPanel.BlackWhiteMode = BlackWhiteMode.White;
        AutoShape white = SceneLintRulesTests.Rectangle(deck, 400, 100, 100, 100, 255, 255, 255);
        white.BlackWhiteMode = BlackWhiteMode.White;
        Assert.IsEmpty(deck.Findings("PSL2406"));

        // The panel becomes white with an outline that does not touch the shape on it.
        panel.BlackWhiteMode = BlackWhiteMode.Automatic;
        Assert.AreEqual(ElementRef.Of(onPanel), deck.Findings("PSL2406").Single().Ref);
    }
}
