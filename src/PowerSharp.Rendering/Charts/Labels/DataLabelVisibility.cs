// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Tells which points have a label (T17.16.05, FR-CHR-092 to FR-CHR-094).</summary>
internal static class DataLabelVisibility
{
    /// <summary>Tells whether the series can have labels at all; those of a surface have none.</summary>
    internal static bool CanHaveLabels(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return series.GroupOrNull is { } group && group.Kind is not (ChartGroupKind.Surface or ChartGroupKind.Surface3D) && (series.DataLabels ?? group.DataLabels) is not null;
    }

    /// <summary>Tells whether a point has a label: it has a value that is drawn, and the label is not deleted and has a part or a text of its own.</summary>
    internal static bool IsShown(DataLabelResolver label, PlottedSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return label.Point < series.States.Length && series.States[label.Point] == ChartPointState.Value && label.IsVisible;
    }

    /// <summary>Tells whether the label of a point is drawn that is beyond an end of the axis (<c>c:showDLblsOverMax</c>).</summary>
    internal static bool IsShown(DataLabelAnchor anchor, bool showsBeyondAxis)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        return showsBeyondAxis || !anchor.IsBeyondAxis;
    }
}
