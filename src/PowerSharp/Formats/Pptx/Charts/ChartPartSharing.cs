// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Finds the frames of a presentation that show the same chart part (SR-CHM-007). They have models of their own, and keep the part together until one of the charts changes.</summary>
internal sealed class ChartPartSharing
{
    // The frames that were read with each part, in the order of the pages. A clone gets a copy of the part in any case.
    private readonly Dictionary<PartName, List<ChartFrame>> _users = [];

    /// <summary>Collects the frames.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="pages">The pages that are saved.</param>
    public ChartPartSharing(Presentation presentation, IEnumerable<SlideBase> pages)
    {
        foreach (ChartFrame frame in pages.SelectMany(static page => page.Shapes.Descendants()).OfType<ChartFrame>())
        {
            if (PageShapeReaders.FindHome(presentation, frame) is { Imported: null } home && !home.Readers.IsClone(frame) && home.Readers.Charts.GetParts(frame) is { } parts)
            {
                if (!_users.TryGetValue(parts.Chart.Name, out List<ChartFrame>? frames))
                {
                    _users.Add(parts.Chart.Name, frames = []);
                }

                frames.Add(frame);
            }
        }
    }

    /// <summary>Tells whether a changed chart has to leave its part to others: to one that did not change, or to the first one when all changed.</summary>
    /// <param name="part">The part.</param>
    /// <param name="frame">The frame with the changed chart.</param>
    /// <returns><see langword="true"/> when the chart needs a part of its own.</returns>
    public bool MustSplit(PartName part, ChartFrame frame)
    {
        if (!_users.TryGetValue(part, out List<ChartFrame>? frames))
        {
            return false;
        }

        ChartFrame owner = frames.Find(static other => !ChartDirtyTracker.IsChanged(other)) ?? frames[0];
        return !ReferenceEquals(owner, frame);
    }
}
