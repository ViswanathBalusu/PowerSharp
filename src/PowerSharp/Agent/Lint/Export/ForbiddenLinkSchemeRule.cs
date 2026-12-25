// Copyright (c) PowerSharp contributors. Licensed under the MIT license.


namespace PowerSharp.AgentInterface.Lint.Export;

// PSL2704: a link with a scheme that runs code or carries data, which every exporter drops (spec 27 FR-PDF-231).
internal sealed class ForbiddenLinkSchemeRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2704", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        foreach ((HyperlinkUse use, ElementRef reference) in ExportedLinks.Read(context, ExportLintSettings.Of(context)))
        {
            if (use.Value.Classify() == HyperlinkRisk.UnsafeScheme)
            {
                context.Report(reference, suggestedOps: [ExportedLinks.Remove(use, reference)]);
            }
        }
    }
}
