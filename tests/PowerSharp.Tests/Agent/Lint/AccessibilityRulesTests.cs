// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The accessibility rules PSL3810, PSL3812, PSL3813 and PSL3814 (T38.04.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-050")]
public sealed class AccessibilityRulesTests
{
    // A PNG of one pixel.
    private static readonly byte[] s_picture = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    [TestMethod]
    [Requirement("FR-AIX-052")]
    [Requirement("FR-AIX-163")]
    public void APictureWithoutAltText_IsReportedAndOnlyATitleGivesAFix()
    {
        var kit = new LintTestKit(new DeckLinter(), new OperationEngine(OperationRegistry.Core));
        kit.Verify(new LintFixture
        {
            RuleId = "PSL3810",
            Positive = static () => NewDeck(static shapes => _ = AddPicture(shapes)),
            Negative = static () => NewDeck(static shapes => AddPicture(shapes).AltText = "A red dot"),
            SuggestsFix = false,
        });
        kit.Verify(new LintFixture
        {
            RuleId = "PSL3810",
            Positive = static () => NewDeck(static shapes => AddPicture(shapes).AltTextTitle = "A red dot"),
            Negative = static () => NewDeck(static shapes => AddPicture(shapes).IsDecorative = true),
            SuggestsFix = true,
        });
    }

    [TestMethod]
    [Requirement("FR-AIX-052")]
    public void TheFix_UsesTheTitleWhenThereIsOne()
    {
        using Presentation deck = NewDeck(static shapes =>
        {
            AddPicture(shapes).AltTextTitle = "A red dot";
            AddPicture(shapes).AltText = " ";
        });

        LintFinding[] findings = Run(deck, "PSL3810");

        Assert.HasCount(2, findings);
        Assert.AreEqual("A red dot", ((SetAltTextOperation)findings[0].SuggestedOps.Single()).AltText);
        Assert.IsEmpty(findings[1].SuggestedOps);
        Assert.Contains("RenderForVision", findings[1].Message);
        Assert.Contains("picture", findings[0].Message);
    }

    [TestMethod]
    public void AGroupWithAltText_CoversItsMembers()
    {
        using Presentation deck = NewDeck(static shapes =>
        {
            _ = AddPicture(shapes);
            _ = AddPicture(shapes);
        });
        ShapeTree tree = deck.Slides[0].Shapes;
        GroupShape group = tree.Group([.. tree.Shapes]);
        Assert.HasCount(2, Run(deck, "PSL3810"));

        group.AltText = "Two dots";

        Assert.IsEmpty(Run(deck, "PSL3810"));
    }

    [TestMethod]
    public void ShapesWithText_AndHiddenPictures_NeedNoAltText()
    {
        using Presentation deck = NewDeck(static shapes =>
        {
            _ = shapes.Shapes.AddTextBox(default, "Text");
            AddPicture(shapes).IsHidden = true;
        });

        Assert.IsEmpty(Run(deck, "PSL3810"));
    }

    [TestMethod]
    [DataRow(2, false, 1)]
    [DataRow(2, true, 0)]
    [DataRow(1, false, 0)]
    public void ATableWithoutAHeaderRow_IsReported(int rows, bool header, int expected)
    {
        using Presentation deck = NewDeck(shapes =>
        {
            var table = new Table([new Length(100), new Length(100)], [.. Enumerable.Repeat(new Length(50), rows)]);
            shapes.Shapes.Add(table);
            table.Options = table.Options with { FirstRow = header };
        });

        Assert.HasCount(expected, Run(deck, "PSL3812"));
    }

    [TestMethod]
    [DataRow("click here", true)]
    [DataRow("  Click  HERE! ", true)]
    [DataRow("Learn more \u2192", true)]
    [DataRow("https://example.com/a?b=c", true)]
    [DataRow("<www.example.com>", true)]
    [DataRow("Annual report 2026", false)]
    [DataRow("https://example.com is the shop", false)]
    [DataRow("Read more about prices", false)]
    [DataRow("sales@example.com", false)]
    [DataRow("", false)]
    public void LinkText_IsJudged(string text, bool isEmpty)
    {
        Assert.AreEqual(isEmpty, AccessibilityRules.IsEmptyLinkText(text));
    }

    [TestMethod]
    public void ALinkOfSeveralRuns_IsOneText()
    {
        using Presentation deck = NewDeck(static shapes =>
        {
            Paragraph paragraph = shapes.Shapes.AddTextBox(default, "For prices ").TextBody!.Paragraphs[0];
            var link = Hyperlink.ToUrl("https://example.com/prices");
            paragraph.AppendRun("click ").Properties.ClickHyperlink = link;
            paragraph.AppendRun("here").Properties.ClickHyperlink = link;
            _ = paragraph.AppendRun(" or see the ");
            paragraph.AppendRun("price list").Properties.ClickHyperlink = link;
        });

        LintFinding finding = Assert.ContainsSingle(Run(deck, "PSL3813"));

        Assert.AreEqual("click here", finding.Values.Single().Text);
        Assert.IsTrue(finding.Ref.ToString().StartsWith("slide:256/shape:", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TextWithoutALanguage_IsReportedOnlyInAMixedDeck()
    {
        using Presentation deck = NewDeck(static shapes =>
        {
            AddText(shapes, "Good morning", "en-US");
            AddText(shapes, "Good evening", "en-GB");
            AddText(shapes, "Hello", null);
            AddText(shapes, "2026", null);
        });
        Assert.IsEmpty(Run(deck, "PSL3814"));

        AddText(deck.Slides[0].Shapes, "Guten Tag", "de-DE");

        LintFinding finding = Assert.ContainsSingle(Run(deck, "PSL3814"));
        Assert.AreEqual(ElementRef.Of(deck.Slides[0].Shapes.Shapes[2]), finding.Ref);
        Assert.AreEqual("de, en|Hello", string.Join('|', finding.Values.Select(static value => value.Text)));
    }

    [TestMethod]
    public void TheFindings_NameTheWcagCriteria()
    {
        string[] expected = ["PSL3810 1.1.1", "PSL3812 1.3.1", "PSL3813 2.4.4", "PSL3814 3.1.2"];
        foreach (string pair in expected)
        {
            Assert.IsTrue(LintRuleRegistry.Core.TryGetRule(pair[..7], out LintRuleDescriptor? rule), pair);
            Assert.Contains("WCAG " + pair[8..], rule.Info.MessageTemplate, pair);
        }
    }

    private static Presentation NewDeck(Action<ShapeTree> fill)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.Clear();
        fill(slide.Shapes);
        return presentation;
    }

    private static Shape AddPicture(ShapeTree tree)
    {
        Shape picture = tree.Shapes.AddPicture(((SlideBase)tree.Parent!).HomePresentation.Images.Add(s_picture).Reference);
        picture.AltText = null;
        return picture;
    }

    private static void AddText(ShapeTree tree, string text, string? language)
    {
        ((Run)tree.Shapes.AddTextBox(default, text).TextBody!.Paragraphs[0].Items[0]).Properties.Language = language;
    }

    private static LintFinding[] Run(Presentation deck, string rule)
    {
        LintOptions options = new LintOptions { OnlyEnabledRules = true }.WithRule(rule, new LintRuleSettings { Enabled = true });
        return [.. new DeckLinter().Lint(deck, options).Findings];
    }
}
