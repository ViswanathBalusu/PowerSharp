// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0710: links with an unsafe scheme, to a program or macro, or to a local file (Hyperlink.Classify, FR-DOM-228, FR-DOM-229).
internal sealed class UnsafeHyperlinkRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0710", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        foreach (HyperlinkUse use in HyperlinkQuery.ReadPresentation(context.Presentation))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            string? risk = use.Value.Classify() switch
            {
                HyperlinkRisk.UnsafeScheme => "a script or data address",
                HyperlinkRisk.Program => "a program",
                HyperlinkRisk.Macro => "a macro",
                HyperlinkRisk.ExternalFile => "a local file",
                _ => null,
            };
            if (risk is not null)
            {
                LinkFindings.Report(context, use, "The link leads to {target}.", [new LintValue("target", risk)]);
            }
        }
    }
}
