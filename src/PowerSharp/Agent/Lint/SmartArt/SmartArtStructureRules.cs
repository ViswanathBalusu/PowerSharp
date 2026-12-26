// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.RichText;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Lint.SmartArt;

/// <summary>PSL1801 too many top-level nodes, PSL1802 hidden nodes and PSL1803 nodes without text (spec 18 section 12.4, T18.26.01).</summary>
internal static class SmartArtStructureRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new CapacityRule(), new HiddenNodeRule(), new EmptyNodeRule()]);

    // The diagrams of a slide with their refs, those of groups too.
    internal static IEnumerable<(SmartArtFrame Frame, ElementRef Reference)> Diagrams(LintContext context)
    {
        foreach (SmartArtFrame frame in ContentRules.Shapes(context.Slide).OfType<SmartArtFrame>())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (ElementRef.TryOf(frame, out ElementRef? reference))
            {
                yield return (frame, reference);
            }
        }
    }

    private sealed class CapacityRule : ILintRule
    {
        private const string Unknown = "maxNodes";

        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL1801",
            LintRuleTarget.Slide,
            [new LintThreshold(Unknown, 8, 1, 500, "The most top-level nodes of a layout that the library does not know.")]);

        public void Check(LintContext context)
        {
            foreach ((SmartArtFrame frame, ElementRef reference) in Diagrams(context))
            {
                SmartArtLayoutInfo? info = SmartArtFixSuggestions.InfoOf(frame.Diagram);
                int limit = info?.RecommendedMaxNodes ?? (int)context.GetThreshold(Unknown);
                int count = frame.Diagram.Nodes.Count;
                if (count > limit)
                {
                    IReadOnlyList<DeckOperation> roomier = SmartArtFixSuggestions.RoomierLayout(info, reference, count);
                    context.Report(
                        reference,
                        "The diagram has {count} and the layout stays readable with {limit}.",
                        [new LintValue("count", count), new LintValue("limit", limit)],
                        roomier.Count > 0 ? roomier : SmartArtFixSuggestions.SplitNodes(context, frame, reference, limit));
                }
            }
        }
    }

    private sealed class HiddenNodeRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1802", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((SmartArtFrame frame, ElementRef reference) in Diagrams(context))
            {
                SmartArtNode[] hidden = [.. frame.Diagram.GetAllNodes().Where(static node => node.IsHidden)];
                if (hidden.Length == 0)
                {
                    continue;
                }

                // How many nodes each reason hides.
                string reasons = string.Join(", ", frame.Diagram.ExplainHiddenNodes(context.CancellationToken)
                    .GroupBy(static why => why.Reason)
                    .OrderBy(static group => group.Key)
                    .Select(static group => FormattableString.Invariant($"{group.Key} {group.Count()}")));
                context.Report(
                    reference,
                    "Count: {count}; keys: {keys}; reasons: {reasons}.",
                    [
                        new LintValue("count", hidden.Length),
                        new LintValue("keys", string.Join(", ", hidden.Take(20).Select(static node => node.Key.ToString()))),
                        new LintValue("reasons", reasons),
                    ],
                    SmartArtFixSuggestions.ShowHidden(
                        SmartArtFixSuggestions.InfoOf(frame.Diagram), reference, frame.Diagram.Nodes.Count, hidden.Max(static node => node.Level), hidden[0]));
            }
        }
    }

    private sealed class EmptyNodeRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1803", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((SmartArtFrame frame, _) in Diagrams(context))
            {
                foreach (SmartArtNode node in frame.Diagram.GetAllNodes())
                {
                    if (string.IsNullOrWhiteSpace(SmartArtTextScope.TextOf(node)) && ElementRef.TryOf(node, out ElementRef? reference))
                    {
                        context.Report(reference, suggestedOps: SmartArtFixSuggestions.DeleteEmpty(node, reference));
                    }
                }
            }
        }
    }
}
