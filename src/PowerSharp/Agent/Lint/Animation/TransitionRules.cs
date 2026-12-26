// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.AgentInterface.Lint.Animations;

/// <summary>PSL2003 (consistent transitions) and PSL2004 (auto-advance faster than the slide reads), spec 20 section 12.4.</summary>
internal static class TransitionRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new Consistency(), new ReadingTime()]);

    private sealed class Consistency : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2003", LintRuleTarget.Deck,
            [new LintThreshold("maxKinds", 3, 1, 100, "The most kinds of transitions of a deck that are not reported.")]);

        public void Check(LintContext context)
        {
            List<Slide> slides = [.. context.Presentation.Slides];
            List<(TransitionKind Kind, Slide First, int Count)> kinds =
            [
                .. slides.Where(static one => one.Transition is { Kind: not TransitionKind.None })
                    .GroupBy(static one => one.Transition!.Kind)
                    .Select(static group => (group.Key, group.First(), group.Count())),
            ];
            int without = slides.Count - kinds.Sum(static one => one.Count);
            if (kinds.Count == 0 || (kinds.Count <= context.GetThreshold("maxKinds") && without == 0))
            {
                return;
            }

            Slide common = kinds.MaxBy(static one => one.Count).First;
            context.Report(
                ElementRef.Deck,
                "The deck has {kinds} kinds of transitions and {without} slides without one.",
                [new LintValue("kinds", kinds.Count), new LintValue("without", without)],
                [new ApplyTransitionToAllOperation { From = ElementRef.Of(common).ToString() }]);
        }
    }

    private sealed class ReadingTime : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2004", LintRuleTarget.Slide,
        [
            new LintThreshold("wordsPerSecond", 3, 0.1, 100, "The words that are read in a second."),
            new LintThreshold("extraSeconds", 2, 0, 3600, "The seconds that a slide stays beyond the reading of its words."),
        ]);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            if (slide.Transition?.AdvanceAfter is not { } after)
            {
                return;
            }

            int words = 0;
            foreach (Shape shape in slide.Shapes.Descendants())
            {
                if (shape is AutoShape { TextBody: { } body, IsHidden: false })
                {
                    words += body.Paragraphs.Sum(static one => one.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length);
                }
            }

            double needed = (words / context.GetThreshold("wordsPerSecond")) + context.GetThreshold("extraSeconds");
            if (words == 0 || after.TotalSeconds >= needed)
            {
                return;
            }

            long milliseconds = (long)Math.Ceiling(needed * 1000);
            var reference = ElementRef.Of(slide);
            context.Report(
                reference,
                "The slide advances after {seconds} s; its {words} words need {neededSeconds} s.",
                [new LintValue("seconds", Math.Round(after.TotalSeconds, 1)), new LintValue("words", words), new LintValue("neededSeconds", Math.Round(needed, 1))],
                [
                    new SetTransitionOperation
                    {
                        Slides = JsonElement.Parse("[\"" + reference + "\"]"),
                        AdvanceAfterMs = JsonElement.Parse(milliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    },
                ]);
        }
    }
}
