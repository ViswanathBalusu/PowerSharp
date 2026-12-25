// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

/// <summary>The created and deleted node refs of a change, and the warning for nodes that it hid (FR-SMA-321).</summary>
internal readonly struct SmartArtChangeReporter
{
    private readonly SmartArtFrame _frame;
    private readonly List<(ElementRef Reference, bool Hidden)> _before;

    private SmartArtChangeReporter(SmartArtFrame frame)
    {
        _frame = frame;
        _before = Nodes(frame);
    }

    internal static SmartArtChangeReporter Before(ApplyContext context, SmartArtFrame frame)
    {
        var reference = ElementRef.Of(frame);
        context.ReportChanging(reference);
        context.ReportChanged(reference);
        return new SmartArtChangeReporter(frame);
    }

    internal static SmartArtChangeReporter Before(ApplyContext context, SmartArtNode node)
    {
        return Before(context, (SmartArtFrame)node.Point.FindAncestor<SmartArtDiagram>()!.Parent!);
    }

    internal void Report(ApplyContext context)
    {
        List<(ElementRef Reference, bool Hidden)> after = Nodes(_frame);
        var before = _before.ToDictionary(static node => node.Reference, static node => node.Hidden);
        var kept = new HashSet<ElementRef>(after.Select(static node => node.Reference));
        foreach ((ElementRef reference, _) in _before.Where(node => !kept.Contains(node.Reference)))
        {
            context.ReportDeleted(reference);
        }

        foreach ((ElementRef reference, _) in after.Where(node => !before.ContainsKey(node.Reference)))
        {
            context.ReportCreated(reference);
        }

        WarnHidden(context, _frame, [.. after.Where(node => node.Hidden && !before.GetValueOrDefault(node.Reference)).Select(static node => node.Reference)]);
    }

    internal static void WarnHidden(ApplyContext context, SmartArtFrame frame, IReadOnlyList<ElementRef> hidden)
    {
        if (hidden.Count > 0)
        {
            string named = string.Join(", ", hidden.Take(20).Select(static reference => reference.ToString()));
            string detail = SmartArtTargets.Number(hidden.Count) + " of them: " + named + ".";
            context.ReportWarning(SmartArtErrors.NodesHidden, "", PsaCodes.Format(SmartArtErrors.NodesHidden, detail), ElementRef.Of(frame).ToString(), hint: PsaCodes.DefaultHint(SmartArtErrors.NodesHidden));
        }
    }

    internal static List<(ElementRef Reference, bool Hidden)> Nodes(SmartArtFrame frame)
    {
        return [.. frame.Diagram.GetAllNodes().Select(static node => (ElementRef.Of(node), node.IsHidden))];
    }
}
