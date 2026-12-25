// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;

namespace PowerSharp.AgentInterface.Lint.Export;

// PSL2703: a link of an exported slide to a slide that is not exported, which every exporter drops (spec 27 FR-PDF-011).
internal sealed class HiddenLinkTargetRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2703", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        foreach ((HyperlinkUse use, ElementRef reference) in ExportedLinks.Read(context, settings))
        {
            if (use.Value is not { ActionType: HyperlinkActionType.Slide, TargetSlide: { } target } || !ReferenceEquals(target.Presentation, context.Presentation) || settings.Exports(target))
            {
                continue;
            }

            // Showing the slide keeps the link, but helps only when nothing else leaves the slide out.
            bool isOnlyHidden = settings.Selects(target);
            DeckOperation fix = isOnlyHidden ? new SetSlideHiddenOperation { Slides = [ElementRef.Of(target).ToString()], Hidden = false } : ExportedLinks.Remove(use, reference);
            context.Report(
                reference,
                "The target {slide} is {reason}.",
                [new LintValue("slide", ElementRef.Of(target).ToString()), new LintValue("reason", isOnlyHidden ? "hidden" : "not selected")],
                [fix]);
        }
    }
}
