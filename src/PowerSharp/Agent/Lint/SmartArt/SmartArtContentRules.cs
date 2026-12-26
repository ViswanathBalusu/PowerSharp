// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.RichText;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Lint.SmartArt;

/// <summary>
/// PSL1806 assistants that the layout has no place for, PSL1807 long node text, PSL1808 a stale or absent drawing, PSL1810 an ignored branch style and PSL1809 overrides on most nodes (spec 18
/// section 12.4, T18.26.02).
/// </summary>
internal static class SmartArtContentRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new AssistantRule(), new WordingRule(), new DrawingRule(), new OverrideRule(), new BranchRule()]);

    private sealed class AssistantRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1806", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((SmartArtFrame frame, _) in SmartArtStructureRules.Diagrams(context))
            {
                if (SmartArtFixSuggestions.InfoOf(frame.Diagram) is not { SupportsAssistants: false })
                {
                    continue;
                }

                foreach (SmartArtNode node in frame.Diagram.GetAllNodes().Where(static node => node.IsAssistant))
                {
                    if (ElementRef.TryOf(node, out ElementRef? reference))
                    {
                        context.Report(reference, suggestedOps: [new SetSmartArtNodeAssistantOperation { Target = reference.ToString(), IsAssistant = false }]);
                    }
                }
            }
        }
    }

    private sealed class WordingRule : ILintRule
    {
        private const string MaxWords = "maxWords";

        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL1807",
            LintRuleTarget.Slide,
            [new LintThreshold(MaxWords, 15, 1, 1000, "The most words of the text of a node.")]);

        public void Check(LintContext context)
        {
            int limit = (int)context.GetThreshold(MaxWords);
            foreach ((SmartArtFrame frame, _) in SmartArtStructureRules.Diagrams(context))
            {
                foreach (SmartArtNode node in frame.Diagram.GetAllNodes())
                {
                    int words = SmartArtTextScope.TextOf(node).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
                    if (words > limit && ElementRef.TryOf(node, out ElementRef? reference))
                    {
                        context.Report(reference, "The node has {words}.", [new LintValue("words", words)]);
                    }
                }
            }
        }
    }

    private sealed class BranchRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1810", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((SmartArtFrame frame, _) in SmartArtStructureRules.Diagrams(context))
            {
                if (SmartArtBranchSupport.Reads(frame.Diagram))
                {
                    continue;
                }

                // Nodes that share a shape share its variable: the first of them speaks for all.
                var stored = new HashSet<object>();
                foreach (SmartArtNode node in frame.Diagram.GetAllNodes())
                {
                    if (node.BranchStyle is not null && frame.Diagram.FindBranchPoint(node.Point) is { } point && stored.Add(point) && ElementRef.TryOf(node, out ElementRef? reference))
                    {
                        context.Report(reference, suggestedOps: [new SetOrgChartBranchOperation { Target = reference.ToString() }]);
                    }
                }
            }
        }
    }

    private sealed class DrawingRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1808", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((SmartArtFrame frame, ElementRef reference) in SmartArtStructureRules.Diagrams(context))
            {
                if (frame.Diagram.DrawingState != SmartArtDrawingState.Fresh)
                {
                    context.Report(reference, suggestedOps: [new RefreshSmartArtDrawingOperation { Target = reference.ToString() }]);
                }
            }
        }
    }

    private sealed class OverrideRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1809", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((SmartArtFrame frame, ElementRef reference) in SmartArtStructureRules.Diagrams(context))
            {
                SmartArtNode[] nodes = [.. frame.Diagram.GetAllNodes()];
                SmartArtNode[] changed = [.. nodes.Where(node => HasOverrides(frame.Diagram, node))];
                if (changed.Length * 2 > nodes.Length)
                {
                    DeckOperation[] reset = [.. changed.Select(static node => new SetSmartArtNodeFormatOperation { Target = ElementRef.Of(node).ToString(), Reset = true })];
                    context.Report(reference, "Nodes with overrides: {changed} of {nodes}.", [new LintValue("changed", changed.Length), new LintValue("nodes", nodes.Length)], reset);
                }
            }
        }

        // As SmartArtNodeFormat.HasOverrides, without building presentation points: a linter only reads.
        private static bool HasOverrides(SmartArtDiagram diagram, SmartArtNode node)
        {
            return SmartArtShapeFormat.HasShapeOverrides(node.Point)
                || SmartArtShapePoints.OfNode(diagram.Data, node.Point).Concat(SmartArtShapePoints.AssociatedWith(diagram.Data, node.Point))
                    .Any(static point => new SmartArtShapeFormat(point).HasOverrides);
        }
    }
}
