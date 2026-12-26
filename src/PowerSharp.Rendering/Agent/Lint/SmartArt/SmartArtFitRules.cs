// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.SmartArt;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.Lint.SmartArt;

/// <summary>
/// PSL1804 text that fits only below the minimum size and PSL1805 text that overflows at the floor of the layout's rules (spec 18 section
/// 12.4). Both read the fit reports of the layout engine that renders (FR-SMA-332).
/// </summary>
internal static class SmartArtFitRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new SmallTextRule(), new OverflowRule()]);

    // The reports of one diagram, one entry per node: its smallest size and largest overflow.
    private static IEnumerable<(ElementRef Target, double SizePt, bool Overflows, double OverflowPt)> Fit(LintContext context, SmartArtFrame frame, ElementRef reference)
    {
        var request = new SmartArtLayoutRequest { ProduceDrawing = false, ReportFit = true };
        SmartArtLayoutResult result = new SmartArtLayoutService().Layout(frame, request, context.CancellationToken);
        var nodes = frame.Diagram.GetAllNodes().ToDictionary(static node => node.Key);
        foreach (IGrouping<SmartArtNodeKey?, SmartArtFitReport> group in result.Fit.GroupBy(static report => report.Node))
        {
            ElementRef target = group.Key is { } key && nodes.TryGetValue(key, out SmartArtNode? node) && ElementRef.TryOf(node, out ElementRef? own)
                ? own
                : reference;
            yield return (target, group.Min(static report => report.FontSizePt), group.Any(static report => report.Overflows), group.Max(static report => report.OverflowPt));
        }
    }

    // What the engine says about the size of the text of each node (FR-SMA-283); laid out again, only for a diagram with findings.
    private static Dictionary<ElementRef, SmartArtTraceEntry> FontSteps(LintContext context, SmartArtFrame frame)
    {
        var request = new SmartArtLayoutRequest { ProduceDrawing = false, ReportFit = false, Trace = true };
        SmartArtLayoutResult result = new SmartArtLayoutService().Layout(frame, request, context.CancellationToken);
        var nodes = frame.Diagram.GetAllNodes().ToDictionary(static node => node.Key);
        var steps = new Dictionary<ElementRef, SmartArtTraceEntry>();
        foreach (SmartArtTraceEntry entry in result.Trace!.Entries)
        {
            if (entry.Step == TraceStep.FontFit && entry.Node is { } key && nodes.TryGetValue(key, out SmartArtNode? node) && ElementRef.TryOf(node, out ElementRef? own))
            {
                steps[own] = entry;
            }
        }

        return steps;
    }

    private static LintValue[] Quote(Dictionary<ElementRef, SmartArtTraceEntry> steps, ElementRef target)
    {
        SmartArtTraceEntry? entry = steps.GetValueOrDefault(target);
        return [new LintValue("step", entry?.Detail ?? "no font step"), new LintValue("element", entry?.ElementPath ?? "none")];
    }

    // A frame a quarter larger as far as the slide has room; without room, a layout that holds more.
    private static IReadOnlyList<DeckOperation> Roomier(LintContext context, SmartArtFrame frame, ElementRef reference)
    {
        Rect2D bounds = frame.GetSlideBounds();
        long width = Math.Max(bounds.Width.Emu, Math.Min(bounds.Width.Emu * 5 / 4, context.Presentation.SlideSize.Width.Emu - bounds.X.Emu));
        long height = Math.Max(bounds.Height.Emu, Math.Min(bounds.Height.Emu * 5 / 4, context.Presentation.SlideSize.Height.Emu - bounds.Y.Emu));
        if (width > bounds.Width.Emu || height > bounds.Height.Emu)
        {
            return [new SetBoundsOperation { Target = reference.ToString(), Width = LengthJson.FromEmu(width), Height = LengthJson.FromEmu(height) }];
        }

        SmartArtLayoutInfo? current = SmartArtFixSuggestions.InfoOf(frame.Diagram);
        return current is null
            ? []
            : SmartArtFixSuggestions.RoomierLayout(current, reference, Math.Max(frame.Diagram.Nodes.Count, current.RecommendedMaxNodes + 1));
    }

    private sealed class SmallTextRule : ILintRule
    {
        private const string Minimum = "minFontSize";

        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL1804",
            LintRuleTarget.Slide,
            [new LintThreshold(Minimum, 10, 1, 400, "The smallest font size, in points, that node text may be fitted to.")],
            requiresLayout: true);

        public void Check(LintContext context)
        {
            double minimum = context.GetThreshold(Minimum);
            foreach ((SmartArtFrame frame, ElementRef reference) in SmartArtStructureRules.Diagrams(context))
            {
                Dictionary<ElementRef, SmartArtTraceEntry>? steps = null;
                foreach ((ElementRef target, double size, _, _) in Fit(context, frame, reference))
                {
                    if (size < minimum)
                    {
                        steps ??= FontSteps(context, frame);
                        context.Report(
                            target,
                            "The text is fitted to {size} pt. Layout: {step}, at {element}.",
                            [new LintValue("size", size), .. Quote(steps, target)],
                            Roomier(context, frame, reference));
                    }
                }
            }
        }
    }

    private sealed class OverflowRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1805", LintRuleTarget.Slide, requiresLayout: true);

        public void Check(LintContext context)
        {
            foreach ((SmartArtFrame frame, ElementRef reference) in SmartArtStructureRules.Diagrams(context))
            {
                Dictionary<ElementRef, SmartArtTraceEntry>? steps = null;
                foreach ((ElementRef target, _, bool overflows, double overflow) in Fit(context, frame, reference))
                {
                    if (overflows)
                    {
                        // A broken word has no height to tell, so its overflow is 0.
                        steps ??= FontSteps(context, frame);
                        context.Report(
                            target,
                            "Overflow in points: {overflow}. Layout: {step}, at {element}.",
                            [new LintValue("overflow", overflow), .. Quote(steps, target)],
                            Roomier(context, frame, reference));
                    }
                }
            }
        }
    }
}
