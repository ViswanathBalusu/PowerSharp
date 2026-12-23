// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Charts;

public sealed partial class ChartSeries
{
    /// <summary>
    /// Changes the type of the series alone, which makes a combination chart (FR-CHM-234). The series goes to the group of the type on the axes; group and axes are created when there are none, and
    /// removed when no series is left on them. What the type does not support, such as trendlines, is removed.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="axisGroup">The axes.</param>
    /// <exception cref="ArgumentException">The type is one of whole charts: a stock chart with volume, <see cref="ChartType.Combination"/> or <see cref="ChartType.Unknown"/>.</exception>
    /// <exception cref="ChartCombinationException">The type cannot be combined with the other series on these axes. The chart is unchanged.</exception>
    public void SetType(ChartType type, AxisGroup axisGroup = AxisGroup.Primary)
    {
        ModelProperty.ThrowIfUndefined(axisGroup, nameof(axisGroup));
        ChartPreset preset = ChartGroupMover.RequireSeriesPreset(type);
        using var batch = ChangeBatch.Begin(Chart);
        ChartGroupMover.Move(this, preset.CreateGroup(), type, axisGroup);
        if (preset.Kind == ChartGroupKind.Bar3D && Group is BarChartGroup group && group.Shape != preset.Shape)
        {
            Shape = preset.Shape;
        }

        ChartPresets.ApplyTo(this, preset);
    }

    /// <summary>Moves the series to the primary or the secondary axes (FR-CHM-111). A new secondary value axis stands at the other side of the chart.</summary>
    /// <param name="axisGroup">The axes.</param>
    /// <exception cref="ChartCombinationException">The type of the series has no secondary axes, no series would be left on the primary axes, or the series cannot be combined with those on the axes. The chart is unchanged.</exception>
    public void SetAxisGroup(AxisGroup axisGroup)
    {
        ModelProperty.ThrowIfUndefined(axisGroup, nameof(axisGroup));
        if (Group.AxisGroup == axisGroup)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(Chart);

        // The new group is like the old one, with its gap width and lines.
        ChartGroup copy = new ChartCloner().Clone(Group);
        copy.SeriesList.DetachAll();
        ChartGroupMover.Move(this, copy, Type, axisGroup);
    }

    /// <summary>Makes the formats of the series and its points automatic.</summary>
    internal void ClearFormats()
    {
        SetPart(ref _format, null);
        SetPart(ref _marker, null);
        PointFormatList.Rekey(static _ => null, static (_, _) => { });
        HierarchyFormats.Rekey(static _ => null, static (_, _) => { });
    }

    /// <summary>Removes what a group does not support.</summary>
    /// <param name="group">The group that the series goes to.</param>
    /// <param name="drop">Is told the names of what is removed.</param>
    internal void RemoveUnsupported(ChartGroup group, Action<string> drop)
    {
        Drop(ChartSeriesFeatures.Marker, _marker is not null, nameof(Marker), () => SetPart(ref _marker, null));
        Drop(ChartSeriesFeatures.Smooth, _smooth, nameof(Smooth), () => ModelProperty.Set(this, ref _smooth, false));
        Drop(ChartSeriesFeatures.InvertIfNegative, _invertIfNegative, nameof(InvertIfNegative), () => ModelProperty.Set(this, ref _invertIfNegative, false));
        Drop(ChartSeriesFeatures.InvertIfNegative, _invertedFillColor is not null, nameof(InvertedFillColor), () => ModelProperty.Set(this, ref _invertedFillColor, null));
        Drop(ChartSeriesFeatures.Explosion, _explosion > 0, nameof(Explosion), () => ModelProperty.Set(this, ref _explosion, 0));
        Drop(ChartSeriesFeatures.Shape, _shape is not null, nameof(Shape), () => ModelProperty.Set(this, ref _shape, null));
        Drop(ChartSeriesFeatures.Bubble3D, _bubble3D, nameof(Bubble3D), () => ModelProperty.Set(this, ref _bubble3D, false));
        Drop(ChartSeriesFeatures.PictureOptions, _pictureOptions is not null, nameof(PictureOptions), () => ModelProperty.Set(this, ref _pictureOptions, null));
        Drop(ChartSeriesFeatures.Trendlines, _trendlines.Count > 0, nameof(Trendlines), _trendlines.DetachAll);
        Drop(ChartSeriesFeatures.ErrorBarsX, FindErrorBars(ErrorBarDirection.X) is not null, "ErrorBarsX", () => RemoveErrorBars(ErrorBarDirection.X));
        Drop(ChartSeriesFeatures.ErrorBarsY, FindErrorBars(ErrorBarDirection.Y) is not null, "ErrorBarsY", () => RemoveErrorBars(ErrorBarDirection.Y));
        if (_bubbleSizes is not null && group.Kind != ChartGroupKind.Bubble)
        {
            SetPart(ref _bubbleSizes, null);
            drop(nameof(BubbleSizes));
        }

        void Drop(ChartSeriesFeatures feature, bool isSet, string name, Action remove)
        {
            if (isSet && !ChartKindCapabilities.Supports(group, feature))
            {
                remove();
                drop(name);
            }
        }
    }
}

/// <summary>Fits a series to a group of another kind.</summary>
internal static class ChartSeriesAdapter
{
    /// <summary>Removes what the group does not support, before the series goes there.</summary>
    /// <param name="series">The series.</param>
    /// <param name="target">The group.</param>
    /// <param name="dropped">Gets what was removed, or <see langword="null"/>.</param>
    public static void Adapt(ChartSeries series, ChartGroup target, List<DroppedChartProperty>? dropped)
    {
        series.RemoveUnsupported(target, Drop);
        bool isXy = target.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
        series.Categories.SetDimension(isXy ? ChartDimension.XValues : ChartDimension.Categories);
        series.Values.SetDimension(isXy ? ChartDimension.YValues : ChartDimension.Values);
        foreach (DataPointFormat point in series.PointFormatList.All.ToArray())
        {
            if (point.Marker is not null && !ChartKindCapabilities.Supports(target, ChartSeriesFeatures.Marker))
            {
                point.ClearMarker();
                Drop("Points.Marker");
            }

            if (point.Explosion is not null && !ChartKindCapabilities.Supports(target, ChartSeriesFeatures.Explosion))
            {
                point.Explosion = null;
                Drop("Points.Explosion");
            }

            if (point.InvertIfNegative is not null && !ChartKindCapabilities.Supports(target, ChartSeriesFeatures.InvertIfNegative))
            {
                point.InvertIfNegative = null;
            }

            if (point.Bubble3D is not null && !ChartKindCapabilities.Supports(target, ChartSeriesFeatures.Bubble3D))
            {
                point.Bubble3D = null;
            }

            if (point.PictureOptions is not null && !ChartKindCapabilities.Supports(target, ChartSeriesFeatures.PictureOptions))
            {
                point.PictureOptions = null;
                Drop("Points.PictureOptions");
            }
        }

        AdaptLabels(series.DataLabels, target, Drop);

        void Drop(string name)
        {
            var property = new DroppedChartProperty(series.Index, name);
            if (dropped is not null && !dropped.Contains(property))
            {
                dropped.Add(property);
            }
        }
    }

    /// <summary>Removes label positions that a group does not allow.</summary>
    /// <param name="labels">The labels, or <see langword="null"/>.</param>
    /// <param name="target">The group.</param>
    /// <param name="drop">Is told when one is removed.</param>
    public static void AdaptLabels(DataLabelSettings? labels, ChartGroup target, Action<string> drop)
    {
        if (labels is null)
        {
            return;
        }

        IReadOnlyList<DataLabelPosition> allowed = ChartKindCapabilities.GetLabelPositions(target.Kind, ChartKindCapabilities.IsStacked(target));
        foreach (DataLabelProperties label in labels.LabelList.All.Cast<DataLabelProperties>().Prepend(labels))
        {
            if (label.Position is { } position && !allowed.Contains(position))
            {
                label.Position = null;
                drop("DataLabels.Position");
            }
        }
    }
}
