// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Sections;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0703: sections without slides.
internal sealed class EmptySectionRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0703", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        if (context.Presentation.SectionsOrNull is not { } sections)
        {
            return;
        }

        foreach (Section section in sections)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (section.Slides.Count > 0 || !ElementRef.TryOf(section, out ElementRef? reference))
            {
                continue;
            }

            context.Report(
                reference,
                "The section '{name}' has no slides.",
                [new LintValue("name", section.Name)],
                [new DeleteSectionOperation { Section = reference.ToString() }]);
        }
    }
}
