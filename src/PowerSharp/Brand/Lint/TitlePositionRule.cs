// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations.Brand;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL4005 (spec 40 FR-ENH-102, FR-ENH-910): an edge of a slide's title differs from the brand kit's title rule for the slide's layout by
/// more than the tolerance of the rule.
/// </summary>
internal sealed class TitlePositionLintRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL4005", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        if (context.Options.BrandKit is not { Titles.Count: > 0 } kit
            || !ElementRef.TryOf(context.Slide, out ElementRef? slide)
            || !TitleRepositioner.TryFind(context.Slide, kit, out Shape? title, out TitleRule? rule)
            || title.IsHidden)
        {
            return;
        }

        long offset = TitleRepositioner.Offset(title, rule);
        if (offset <= rule.Tolerance.Emu)
        {
            return;
        }

        ElementRef target = title.Id == 0 ? slide : slide.Append(RefStep.Shape(title.Id));
        context.Report(
            target,
            "The title is {offset} points from the title position of the layout {layout}.",
            [new LintValue("offset", Math.Round(offset / (double)Length.FromPoints(1).Emu, 2)), new LintValue("layout", rule.LayoutName)],
            !BrandContent.IsPositionLocked(title) && context.IsInScope(target) ? [BrandSuggestion.Apply(kit, target)] : null);
    }
}
