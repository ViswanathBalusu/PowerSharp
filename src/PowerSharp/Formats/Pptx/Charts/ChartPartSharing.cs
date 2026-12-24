// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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
    // The frames that show each chart part and each drawing part.
    private readonly Dictionary<PartName, List<(ChartFrame Frame, ChartFrameReader Home)>> _users = [];

    /// <summary>Collects the frames.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="pages">The pages that are saved.</param>
    public ChartPartSharing(Presentation presentation, IEnumerable<SlideBase> pages)
    {
        foreach (ChartFrame frame in pages.SelectMany(static page => page.Shapes.Descendants()).OfType<ChartFrame>())
        {
            if (PageShapeReaders.FindHome(presentation, frame) is { Imported: null } home && !home.Readers.IsClone(frame) && home.Readers.Charts.GetParts(frame) is { } parts)
            {
                Add(parts.Chart.Name, frame, home.Readers.Charts);
                if (parts.Find(ChartPartFamily.ChartUserShapes)?.Part is { } drawing)
                {
                    Add(drawing.Name, frame, home.Readers.Charts);
                }
            }
        }
    }

    /// <summary>Tells whether a changed chart has to leave a part to others: to one that did not change, or to the first one when all changed.</summary>
    /// <param name="part">The chart part or drawing part.</param>
    /// <param name="frame">The frame with the changed chart.</param>
    /// <param name="isChanged">Tells whether the parts of a chart have to be written.</param>
    /// <returns><see langword="true"/> when the chart needs a part of its own.</returns>
    public bool MustSplit(PartName part, ChartFrame frame, Func<ChartFrame, ChartFrameReader, bool> isChanged)
    {
        ArgumentNullException.ThrowIfNull(isChanged);
        if (!_users.TryGetValue(part, out List<(ChartFrame Frame, ChartFrameReader Home)>? users))
        {
            return false;
        }

        int unchanged = users.FindIndex(user => !isChanged(user.Frame, user.Home));
        return !ReferenceEquals(users[Math.Max(unchanged, 0)].Frame, frame);
    }

    private void Add(PartName part, ChartFrame frame, ChartFrameReader home)
    {
        if (!_users.TryGetValue(part, out List<(ChartFrame Frame, ChartFrameReader Home)>? users))
        {
            _users.Add(part, users = []);
        }

        users.Add((frame, home));
    }
}
