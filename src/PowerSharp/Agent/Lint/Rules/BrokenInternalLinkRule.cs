// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0706: a link to a slide or custom show that the presentation does not have, or to a part of the package that is not a slide.
internal sealed class BrokenInternalLinkRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0706", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        Presentation presentation = context.Presentation;
        foreach (HyperlinkUse use in HyperlinkQuery.ReadPresentation(presentation))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            Hyperlink link = use.Value;
            bool broken = link.ActionType switch
            {
                HyperlinkActionType.Slide => link.TargetSlide is not { } slide || !ReferenceEquals(slide.Presentation, presentation),
                HyperlinkActionType.CustomShow => link.TargetCustomShow is not { } show || !ReferenceEquals(show.Presentation, presentation),
                HyperlinkActionType.Unknown => link.RawAction is null && link.RawTarget is not null && link.Classify() == HyperlinkRisk.Internal,
                _ => false,
            };
            if (broken)
            {
                LinkFindings.Report(context, use, "The target of the link does not exist.", []);
            }
        }
    }
}

// What PSL0706 and PSL0710 share: the ref of the text or shape that holds a link, and the operation that removes the link.
internal static class LinkFindings
{
    internal static void Report(LintContext context, HyperlinkUse use, string detail, LintValue[] values)
    {
        if (!ElementRef.TryOf(use.Container, out ElementRef? reference))
        {
            return;
        }

        var fix = new SetHyperlinkOperation
        {
            Target = reference.ToString(),
            Event = use.Trigger == HyperlinkTrigger.Click ? HyperlinkEvent.Click : HyperlinkEvent.Hover,
            Link = null,
        };
        context.Report(reference, detail, values, [fix]);
    }
}
