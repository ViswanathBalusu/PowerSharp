// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The content rules PSL3828 and PSL3829 (T38.04.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-050")]
public sealed class ContentRulesTests
{
    private static readonly LintRuleSettings s_on = new() { Enabled = true };

    private static readonly LintOptions s_options = new LintOptions { OnlyEnabledRules = true }
        .WithRule("PSL3828", s_on)
        .WithRule("PSL3829", s_on);

    private static (Presentation Presentation, AutoShape Shape) NewDeck(string text)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(default, text);
        return (presentation, shape);
    }

    private static List<LintFinding> Run(Presentation presentation, LintOptions? options = null)
    {
        return [.. new DeckLinter().Lint(presentation, options ?? s_options).Findings];
    }

    private static string Words(int count)
    {
        return string.Join(' ', Enumerable.Repeat("word", count));
    }

    [TestMethod]
    public void MoreWordsThanTheThreshold_AreReportedWithTheCount()
    {
        (Presentation presentation, _) = NewDeck(Words(121));

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual("PSL3828", finding.RuleId);
        Assert.AreEqual("slide:256", finding.Ref.ToString());
        Assert.AreEqual(121d, finding.Values.Single().Number);
    }

    [TestMethod]
    public void TheThresholdItself_AndPunctuation_AreNotReported()
    {
        (Presentation presentation, _) = NewDeck(Words(120) + " - & ...");

        Assert.IsEmpty(Run(presentation));
    }

    [TestMethod]
    public void TheThreshold_CanBeConfigured_AndIdeographsCountOneEach()
    {
        (Presentation presentation, _) = NewDeck("two words \u65E5\u672C\u8A9E");
        LintOptions options = s_options.WithRule("PSL3828", new LintRuleSettings
        {
            Enabled = true,
            Thresholds = new Dictionary<string, double> { ["maxWords"] = 4 },
        });

        Assert.AreEqual(5d, Run(presentation, options).Single(static finding => finding.RuleId == "PSL3828").Values.Single().Number);
    }

    [TestMethod]
    public void ATypefaceOutsideTheTheme_IsReportedOnceForTheShape()
    {
        (Presentation presentation, AutoShape shape) = NewDeck("abc");
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        ((Run)paragraph.Items[0]).Properties.Latin = new TextFont("Contoso Sans");
        paragraph.AppendRun("def").Properties.Latin = new TextFont("Contoso Sans");

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual("PSL3829", finding.RuleId);
        Assert.AreEqual("slide:256/shape:2", finding.Ref.ToString());
        Assert.AreEqual("Contoso Sans", finding.Values.Single().Text);
    }

    [TestMethod]
    public void ThemeFontsAndColors_AreNotReported()
    {
        (Presentation presentation, AutoShape shape) = NewDeck("abc");
        ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Properties.Latin = TextFont.FromTheme(ThemeFontRef.MajorLatin);
        shape.Format.Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent3));
        // A literal color that equals a theme color is that color.
        shape.Format.Line = new LineProperties { Fill = new SolidFill(ColorSpec.FromSrgb(presentation.Masters[0].Theme.Colors[ThemeColorSlot.Accent1].Srgb)) };

        Assert.IsEmpty(Run(presentation));
    }

    [TestMethod]
    public void AColorOutsideTheTheme_IsReportedAsHex()
    {
        (Presentation presentation, AutoShape shape) = NewDeck("abc");
        shape.Format.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 255));

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual("PSL3829", finding.RuleId);
        Assert.AreEqual("#FF00FF", finding.Values.Single().Text);
    }
}
