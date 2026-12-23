// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Objects;

// deleteElement for the items of chapter 15 that are no shapes: ActiveX controls and the items of a summary zoom (FR-MED-420).
internal static class DeleteObjectApplier
{
    internal static bool Handles(object node)
    {
        return node is ActiveXControl or SummaryZoomItem;
    }

    // Removes the items and gives the shapes that are left to delete. Every ref is resolved before anything goes, because the refs of items are positions.
    internal static List<Shape> Apply(IReadOnlyList<string> targets, ApplyContext context)
    {
        var nodes = targets.Select(context.ResolveReference<object>).Distinct(ReferenceEqualityComparer.Instance).ToList();
        var refs = nodes.ToDictionary(static node => node, static node => ElementRef.Of(node), ReferenceEqualityComparer.Instance);
        var shapes = nodes.OfType<Shape>().ToList();
        foreach (ActiveXControl control in nodes.OfType<ActiveXControl>().ToList())
        {
            var slide = (Slide)control.FindAncestor<SlideBase>()!;
            context.ReportChanging(ElementRef.Of(slide));
            _ = slide.Controls.Remove(control);
            context.ReportDeleted(refs[control]);
        }

        foreach (IGrouping<SummaryZoomFrame, SummaryZoomItem> group in nodes.OfType<SummaryZoomItem>().GroupBy(static item => item.FindAncestor<SummaryZoomFrame>()!).ToList())
        {
            SummaryZoomFrame zoom = group.Key;
            if (shapes.Contains(zoom))
            {
                continue;
            }

            // A summary zoom has at least one item, so the zoom goes with its last one.
            if (group.Count() == zoom.Items.Count)
            {
                shapes.Add(zoom);
                continue;
            }

            context.ReportChanging(ElementRef.Of(zoom));
            foreach (SummaryZoomItem item in group.ToList())
            {
                zoom.RemoveItem(item);
                context.ReportDeleted(refs[item]);
            }
        }

        return shapes;
    }
}
