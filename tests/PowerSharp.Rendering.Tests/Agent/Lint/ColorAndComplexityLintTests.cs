// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>PSL2405 and PSL2407 (T24.21.05): fills that only their hue tells apart, and slides that take long to export.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-523")]
public sealed class ColorAndComplexityLintTests
{
    /// <summary>Red has the gray 76 of 255 and the green (0, 130, 0) has it too.</summary>
    [TestMethod]
    [DataRow(200)]
    [DataRow(205)]
    [DataRow(150)]
    public void Psl2405_AdjacentRedAndGreenOfOneGray_AreReported(int x)
    {
        using var deck = new LayoutLintDeck();
        AutoShape red = SceneLintRulesTests.Rectangle(deck, 100, 100, 100, 100, 255, 0, 0);
        AutoShape green = SceneLintRulesTests.Rectangle(deck, x, 100, 100, 100, 0, 130, 0);

        LintFinding finding = deck.Findings("PSL2405").Single();

        Assert.AreEqual(ElementRef.Of(green), finding.Ref);
        StringAssert.Contains(finding.Message, "that of " + ElementRef.Of(red) + " differ by 120 degrees of hue", StringComparison.Ordinal);
        Assert.IsEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    [DataRow(200, 0, 0, 139, DisplayName = "Dark blue has another gray")]
    [DataRow(200, 200, 20, 0, DisplayName = "Another red has nearly the hue")]
    [DataRow(200, 76, 76, 76, DisplayName = "A gray has no hue")]
    [DataRow(250, 0, 130, 0, DisplayName = "Far apart")]
    public void Psl2405_OtherPairs_AreNotReported(int x, int red, int green, int blue)
    {
        using var deck = new LayoutLintDeck();
        _ = SceneLintRulesTests.Rectangle(deck, 100, 100, 100, 100, 255, 0, 0);
        _ = SceneLintRulesTests.Rectangle(deck, x, 100, 100, 100, (byte)red, (byte)green, (byte)blue);

        Assert.IsEmpty(deck.Findings("PSL2405"));
    }

    [TestMethod]
    public void Psl2405_TheThresholds_AreRespected()
    {
        using var deck = new LayoutLintDeck();
        _ = SceneLintRulesTests.Rectangle(deck, 100, 100, 100, 100, 255, 0, 0);
        _ = SceneLintRulesTests.Rectangle(deck, 250, 100, 100, 100, 0, 150, 0);

        Assert.IsEmpty(SceneLintRulesTests.Findings(deck, "PSL2405", "maxGap", 60));
        Assert.IsEmpty(SceneLintRulesTests.Findings(deck, "PSL2405", "maxGrayDifferencePercent", 10));
        LintOptions options = LintOptions.Default.WithRule(
            "PSL2405",
            new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["maxGap"] = 60, ["maxGrayDifferencePercent"] = 10 } });
        Assert.HasCount(1, Lint(deck, options, "PSL2405"));
        options = options.WithRule(
            "PSL2405",
            new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["maxGap"] = 60, ["maxGrayDifferencePercent"] = 10, ["minHueDifference"] = 121 } });
        Assert.IsEmpty(Lint(deck, options, "PSL2405"));
    }

    /// <summary>Six tables of 3,500 filled cells with text.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = false)]
    public void Psl2407_ASlideOf60000Commands_IsReported()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa");
        Assert.IsEmpty(deck.Findings("PSL2407"));

        for (int i = 0; i < 6; i++)
        {
            Table table = deck.Slide.Shapes.Shapes.AddTable(50, 70, FitTestDeck.Bounds(10, 10, 700, 500));
            foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
            {
                cell.TextBody!.SetText("a");
            }
        }

        int commands = deck.Measurement.Scenes.GetComplexity(deck.Slide, default).Commands;
        Assert.IsGreaterThan(60_000, commands);
        LintFinding finding = deck.Findings("PSL2407").Single();
        Assert.AreEqual(ElementRef.Of(deck.Slide), finding.Ref);
        StringAssert.Contains(finding.Message, commands.ToString(CultureInfo.InvariantCulture) + " drawing commands", StringComparison.Ordinal);
        Assert.IsEmpty(SceneLintRulesTests.Findings(deck, "PSL2407", "maxCommands", commands));
    }

    [TestMethod]
    public void Psl2407_ALargePictureWithSoftEdges_IsReported()
    {
        using var deck = new CompressionDeck();
        PictureFrame picture = deck.Picture(deck.Add(CompressionDeck.Png(40, 30)), 8 * CompressionDeck.Inch, 5 * CompressionDeck.Inch);
        using var measurement = new LayoutMeasurement();
        DeckLinter linter = new(new LintRuleRegistryBuilder().Add(new RenderingLintModule(measurement)).Build());
        Assert.IsFalse(linter.Lint(deck.Presentation).Findings.Any(static finding => finding.RuleId == "PSL2407"));

        picture.Format.Effects = EffectList.Empty with { SoftEdge = new SoftEdge(Length.FromPoints(10)) };

        LintFinding finding = linter.Lint(deck.Presentation).Findings.Single(static finding => finding.RuleId == "PSL2407");
        double percent = finding.Values.Single(static value => value.Name == "percent").Number!.Value;
        Assert.IsGreaterThan(25, percent);
        LintOptions options = LintOptions.Default.WithRule("PSL2407", new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["maxPicturePercent"] = percent + 1 } });
        Assert.IsFalse(linter.Lint(deck.Presentation, options).Findings.Any(static finding => finding.RuleId == "PSL2407"));
    }

    private static LintFinding[] Lint(LayoutLintDeck deck, LintOptions options, string rule)
    {
        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().Add(new RenderingLintModule(deck.Measurement)).Build()).Lint(deck.Presentation, options);
        return [.. report.Findings.Where(finding => finding.RuleId == rule)];
    }
}
