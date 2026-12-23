// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Layouts;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0701: layouts without slides that are not preserved. Layouts of a master that PSL0702 removes as a whole are not counted.
internal sealed class UnusedLayoutsRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0701", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        Presentation presentation = context.Presentation;
        List<SlideMaster> removable = presentation.Masters.FindUnused(ignorePreserve: false);
        var unused = new List<SlideLayout>();
        foreach (SlideMaster master in presentation.Masters)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (!removable.Contains(master))
            {
                unused.AddRange(master.Layouts.FindUnused());
            }
        }

        if (unused.Count == 0)
        {
            return;
        }

        context.Report(
            ElementRef.Deck,
            "{count} of the layouts are not used: {layouts}.",
            [new LintValue("count", unused.Count), new LintValue("layouts", DocumentRules.Listed(unused.Cast<ModelNode>()))],
            [new RemoveUnusedLayoutsOperation()]);
    }
}
