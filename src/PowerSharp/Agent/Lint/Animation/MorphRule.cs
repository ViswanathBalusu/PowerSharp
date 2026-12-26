// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.Animation.Morph;
using PowerSharp.Transitions;

namespace PowerSharp.AgentInterface.Lint.Animations;

/// <summary>PSL2007 (spec 20 section 12.4): a Morph transition with nothing to morph.</summary>
internal static class MorphRule
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new Rule()]);

    private sealed class Rule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2007", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            if (slide.Transition is not { Kind: TransitionKind.Morph })
            {
                return;
            }

            Slide? previous = context.Presentation.Slides.TakeWhile(one => one != slide).LastOrDefault();
            if (previous is not null && MorphMatcher.Match(previous, slide).Count > 0)
            {
                return;
            }

            var reference = ElementRef.Of(slide);
            context.Report(
                reference,
                previous is null ? "The first slide has no slide to morph from." : "No shape of the slide matches one of the previous slide.",
                null,
                [new SetTransitionOperation { Slides = JsonElement.Parse("[\"" + reference + "\"]"), Kind = "fade" }]);
        }
    }
}
