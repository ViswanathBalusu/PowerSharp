// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Layouts;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0702: masters none of whose layouts has a slide.
internal sealed class UnusedMastersRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0702", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        List<SlideMaster> unused = context.Presentation.Masters.FindUnused(ignorePreserve: false);
        if (unused.Count == 0)
        {
            return;
        }

        context.Report(
            ElementRef.Deck,
            "{count} of the masters are not used: {masters}.",
            [new LintValue("count", unused.Count), new LintValue("masters", DocumentRules.Listed(unused.Cast<ModelNode>()))],
            [new RemoveUnusedMastersOperation()]);
    }
}
