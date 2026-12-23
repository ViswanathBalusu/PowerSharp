// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Charts;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Charts;

/// <summary>Runs the chart rules on a <see cref="ChartTestDeck"/> with its font, and applies what they suggest.</summary>
internal static class ChartLintDeck
{
    internal static LintFinding[] Find(ChartTestDeck deck, string rule, params (string Name, double Value)[] thresholds)
    {
        using var measurement = new LayoutMeasurement(null, deck.Fonts);
        var linter = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build());
        LintOptions options = LintOptions.Default;
        if (thresholds.Length > 0)
        {
            options = options.WithRule(rule, new LintRuleSettings { Thresholds = thresholds.ToDictionary(static item => item.Name, static item => item.Value) });
        }

        return [.. linter.Lint(deck.Presentation, options).Findings.Where(finding => finding.RuleId == rule)];
    }

    internal static LintFinding Single(ChartTestDeck deck, string rule, params (string Name, double Value)[] thresholds)
    {
        LintFinding[] findings = Find(deck, rule, thresholds);
        Assert.HasCount(1, findings, string.Join('\n', findings.Select(static finding => finding.Message)));
        return findings[0];
    }

    /// <summary>Applies the operations of a finding and returns their names.</summary>
    internal static string Apply(ChartTestDeck deck, LintFinding finding)
    {
        Assert.IsNotEmpty(finding.SuggestedOps, finding.Message);
        ApplyResult result = deck.Presentation.Apply([.. finding.SuggestedOps], ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        return string.Join('|', finding.SuggestedOps.Select(static operation => operation.Op));
    }

    /// <summary>Gets the part of the ref after the chart.</summary>
    internal static string PartOf(ElementRef reference)
    {
        string text = reference.ToString();
        return text[(text.IndexOf("/chart", StringComparison.Ordinal) + "/chart".Length)..];
    }

    internal static double NumberOf(LintFinding finding, string name)
    {
        return finding.Values.Single(value => value.Name == name).Number!.Value;
    }
}
