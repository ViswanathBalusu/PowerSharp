// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>PSL2401 to PSL2404 (T24.21.04): elements behind others, slides that show nothing, links to hidden slides and notes without room.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-523")]
[Requirement("FR-AIX-052")]
public sealed class SceneLintRulesTests
{
    [TestMethod]
    public void Psl2401_AnElementBehindOthers_ComesToTheFront()
    {
        using var deck = new LayoutLintDeck();
        AutoShape hidden = Rectangle(deck, 120, 120, 50, 50);
        AutoShape cover = Rectangle(deck, 100, 100, 200, 200);

        LintFinding finding = deck.FixAndRecheck("PSL2401");

        Assert.AreEqual(ElementRef.Of(hidden), finding.Ref);
        StringAssert.Contains(finding.Message, "100 percent of it is behind " + ElementRef.Of(cover) + ".", StringComparison.Ordinal);
        Assert.AreSame(hidden, deck.Slide.Shapes.Shapes[^1]);
    }

    /// <summary>Two elements that each hide a half hide it together.</summary>
    [TestMethod]
    public void Psl2401_CountsTheElementsAboveTogether()
    {
        using var deck = new LayoutLintDeck();
        _ = Rectangle(deck, 150, 100, 100, 50);
        _ = Rectangle(deck, 100, 90, 100, 100);
        AutoShape right = Rectangle(deck, 200, 90, 100, 100);

        Assert.HasCount(1, deck.Findings("PSL2401"));

        right.Format.Fill = Fill.None;
        Assert.IsEmpty(deck.Findings("PSL2401"));
    }

    [TestMethod]
    public void Psl2401_TheThreshold_DecidesHowMuchIsHidden()
    {
        using var deck = new LayoutLintDeck();
        _ = Rectangle(deck, 100, 100, 100, 100);
        _ = Rectangle(deck, 100, 100, 80, 200);

        Assert.IsEmpty(deck.Findings("PSL2401"));
        Assert.HasCount(1, Findings(deck, "PSL2401", "minCoveredPercent", 80));
        Assert.IsEmpty(Findings(deck, "PSL2401", "minCoveredPercent", 81));
    }

    /// <summary>A shape in a group moves in its group, and the group moves when what hides the shape is beside the group.</summary>
    [TestMethod]
    public void Psl2401_AShapeInAGroup_ComesOutWithItsGroup()
    {
        using var deck = new LayoutLintDeck();
        AutoShape hidden = Rectangle(deck, 120, 120, 20, 20);
        AutoShape other = Rectangle(deck, 400, 120, 20, 20);
        GroupShape group = deck.Slide.Shapes.Group([hidden, other]);
        _ = Rectangle(deck, 100, 100, 60, 60);

        LintFinding finding = deck.FixAndRecheck("PSL2401");

        Assert.AreEqual(ElementRef.Of(hidden), finding.Ref);
        Assert.AreEqual(ElementRef.Of(group).ToString(), ((SetZOrderOperation)finding.SuggestedOps.Single()).Targets.Single());
    }

    /// <summary>A group that is hidden is one finding and not one for each of its shapes.</summary>
    [TestMethod]
    public void Psl2401_AHiddenGroup_IsOneFinding()
    {
        using var deck = new LayoutLintDeck();
        GroupShape group = deck.Slide.Shapes.Group([Rectangle(deck, 120, 120, 20, 20), Rectangle(deck, 150, 120, 20, 20)]);
        _ = Rectangle(deck, 100, 100, 200, 200);

        Assert.AreEqual(ElementRef.Of(group), deck.FixAndRecheck("PSL2401").Ref);
    }

    /// <summary>Of two shapes on one place one is always hidden, so no order is suggested.</summary>
    [TestMethod]
    public void Psl2401_AnOrderThatHidesTheOther_IsNotSuggested()
    {
        using var deck = new LayoutLintDeck();
        _ = Rectangle(deck, 100, 100, 100, 100);
        _ = Rectangle(deck, 100, 100, 100, 100);

        Assert.IsEmpty(deck.Findings("PSL2401").Single().SuggestedOps);
    }

    /// <summary>A shape without a fill, a line and text shows nothing, so nothing of it is hidden; a text over a panel hides little of it.</summary>
    [TestMethod]
    public void Psl2401_WhatDrawsNothing_AndAPanelBehindText_AreNotReported()
    {
        using var deck = new LayoutLintDeck();
        AutoShape blank = Rectangle(deck, 120, 120, 50, 50);
        blank.Format.Fill = Fill.None;
        blank.Format.Line = new LineProperties(fill: Fill.None);
        _ = Rectangle(deck, 100, 100, 200, 200);
        _ = deck.Box("aaaa", 100, 100, 200, 200);

        Assert.IsEmpty(deck.Findings("PSL2401"));
    }

    [TestMethod]
    public void Psl2401_ShapesThatAppearOneAfterTheOther_AreNotReported()
    {
        using var deck = new LayoutLintDeck();
        _ = Rectangle(deck, 120, 120, 50, 50);
        AutoShape cover = Rectangle(deck, 100, 100, 200, 200);

        _ = deck.Slide.GetOrCreateTiming().MainSequence.AddEffect(cover, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);

        Assert.IsEmpty(deck.Findings("PSL2401"));
    }

    [TestMethod]
    public void Psl2402_ASlideThatShowsNothing_IsReported()
    {
        using var deck = new LayoutLintDeck();
        Slide empty = deck.Presentation.Slides.Add(deck.Slide.Layout!);
        _ = deck.Box("aaaa");

        LintFinding finding = deck.Findings("PSL2402").Single();

        Assert.AreEqual(ElementRef.Of(empty), finding.Ref);
        Assert.IsNotEmpty(empty.Shapes.Shapes);
        StringAssert.Contains(finding.Message, "None of its " + empty.Shapes.Shapes.Count.ToString(CultureInfo.InvariantCulture) + " shapes is drawn", StringComparison.Ordinal);
        Assert.IsEmpty(finding.SuggestedOps);

        empty.Hidden = true;
        Assert.IsEmpty(deck.Findings("PSL2402"));
    }

    [TestMethod]
    public void Psl2403_ALinkToAHiddenSlide_ShowsTheSlide()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaa");
        Slide target = deck.Presentation.Slides.Add(deck.Slide.Layout!);
        box.ClickAction = Hyperlink.ToSlide(target);
        Assert.IsEmpty(deck.Findings("PSL2403"));

        target.Hidden = true;
        LintFinding finding = deck.FixAndRecheck("PSL2403");

        Assert.AreEqual(ElementRef.Of(box), finding.Ref);
        StringAssert.Contains(finding.Message, ElementRef.Of(target) + ", which is hidden", StringComparison.Ordinal);
        Assert.IsFalse(target.Hidden);
        Assert.IsNotNull(box.ClickAction);
    }

    /// <summary>The body of the notes shrinks unless it says otherwise, so the overflow needs a body that does not.</summary>
    [TestMethod]
    public void Psl2404_NotesWithoutRoom_GetAutofit()
    {
        using var deck = new LayoutLintDeck();
        AutoShape notes = Notes(deck, 40);

        LintFinding finding = deck.FixAndRecheck("PSL2404");

        Assert.AreEqual(ElementRef.Of(notes.TextBody!), finding.Ref);
        Assert.IsInstanceOfType<Autofit.Normal>(notes.TextBody!.Properties.Autofit);
        double points = finding.Values.Single(static value => value.Name == "points").Number!.Value;
        Assert.IsGreaterThan(1, points);
    }

    [TestMethod]
    public void Psl2404_NotesThatFit_AndASmallOverflowUnderTheThreshold_AreNotReported()
    {
        using var deck = new LayoutLintDeck();
        _ = Notes(deck, 3);
        Assert.IsEmpty(deck.Findings("PSL2404"));

        _ = Notes(deck, 40);
        double points = deck.Findings("PSL2404").Single().Values.Single(static value => value.Name == "points").Number!.Value;
        Assert.IsEmpty(Findings(deck, "PSL2404", "tolerance", points + 1));
    }

    internal static AutoShape Rectangle(LayoutLintDeck deck, double x, double y, double width, double height, byte red = 0, byte green = 80, byte blue = 160)
    {
        AutoShape shape = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, FitTestDeck.Bounds(x, y, width, height));
        shape.Format.Fill = LayoutLintDeck.Solid(red, green, blue);
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    internal static LintFinding[] Findings(LayoutLintDeck deck, string rule, string threshold, double value)
    {
        LintOptions options = LintOptions.Default.WithRule(rule, new LintRuleSettings { Thresholds = new Dictionary<string, double> { [threshold] = value } });
        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().Add(new RenderingLintModule(deck.Measurement)).Build()).Lint(deck.Presentation, options);
        return [.. report.Findings.Where(finding => finding.RuleId == rule)];
    }

    private static AutoShape Notes(LayoutLintDeck deck, int lines)
    {
        NotesSlide notes = deck.Slide.EnsureNotes();
        notes.Text = string.Join('\n', Enumerable.Repeat("Line", lines));
        AutoShape body = notes.Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.Placeholder?.Type == PlaceholderType.Body);
        body.EnsureTextBody().Properties.Autofit = new Autofit.None();
        return body;
    }
}
