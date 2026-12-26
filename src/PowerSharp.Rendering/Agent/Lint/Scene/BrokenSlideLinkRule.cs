// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations.Slides;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL2403: a link to a slide that is hidden, or that the deck does not have (spec 24 section 12.3). Exports leave such links out (PS2406).</summary>
internal sealed class BrokenSlideLinkRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2403", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        foreach (HyperlinkUse use in HyperlinkQuery.ReadPresentation(context.Presentation))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (use.Value.ActionType != HyperlinkActionType.Slide)
            {
                continue;
            }

            if (use.Value.TargetSlide is not { } target || !ReferenceEquals(target.Presentation, context.Presentation))
            {
                LinkFindings.Report(context, use, "The deck does not have the slide.", []);
            }
            else if (target.Hidden && ElementRef.TryOf(use.Container, out ElementRef? reference))
            {
                string slide = ElementRef.Of(target).ToString();
                context.Report(reference, "The link leads to {slide}, which is hidden.", [new LintValue("slide", slide)], [new SetSlideHiddenOperation { Slides = [slide], Hidden = false }]);
            }
        }
    }
}
