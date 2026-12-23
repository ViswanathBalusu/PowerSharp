// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0712: hidden slides. Hiding is deliberate, so there is no fix.
internal sealed class HiddenSlidesRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0712", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        List<Slide> hidden = [.. context.Presentation.Slides.Where(static slide => slide.Hidden)];
        if (hidden.Count > 0)
        {
            context.Report(
                ElementRef.Deck,
                "{count} slides are hidden: {slides}.",
                [new LintValue("count", hidden.Count), new LintValue("slides", DocumentRules.Listed(hidden))]);
        }
    }
}
