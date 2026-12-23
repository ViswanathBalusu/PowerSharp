// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Lint.Animations;

/// <summary>Runs one rule of spec 20 section 12.4 on a deck.</summary>
internal static class AnimationLints
{
    public static LintFinding[] Run(Presentation presentation, string rule, LintRuleSettings? settings = null)
    {
        LintOptions options = new LintOptions { OnlyEnabledRules = true }.WithRule(rule, settings ?? new LintRuleSettings { Enabled = true });
        LintReport report = new DeckLinter().Lint(presentation, options);
        Assert.IsEmpty(report.Notes);
        return [.. report.Findings];
    }
}
