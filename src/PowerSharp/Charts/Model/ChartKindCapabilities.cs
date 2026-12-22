// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace PowerSharp.Charts;

/// <summary>What the series of a chart group can have.</summary>
[Flags]
internal enum ChartSeriesFeatures
{
    None = 0,
    Marker = 1,
    Smooth = 1 << 1,
    InvertIfNegative = 1 << 2,
    Explosion = 1 << 3,
    Shape = 1 << 4,
    Bubble3D = 1 << 5,
    PictureOptions = 1 << 6,
    Trendlines = 1 << 7,
    ErrorBarsX = 1 << 8,
    ErrorBarsY = 1 << 9,
    DataTable = 1 << 10,
    SecondaryAxis = 1 << 11,
}

/// <summary>What each kind of chart group supports (spec 16 sections 5.4, 6.4 and 6.5). The setters of the model and the traits of the chart types read this table and no other.</summary>
internal static class ChartKindCapabilities
{
    private const ChartSeriesFeatures Plane = ChartSeriesFeatures.ErrorBarsY | ChartSeriesFeatures.SecondaryAxis;

    private static readonly ImmutableArray<DataLabelPosition> s_clusteredBar = [DataLabelPosition.Center, DataLabelPosition.InsideEnd, DataLabelPosition.InsideBase, DataLabelPosition.OutsideEnd];
    private static readonly ImmutableArray<DataLabelPosition> s_stackedBar = [DataLabelPosition.Center, DataLabelPosition.InsideEnd, DataLabelPosition.InsideBase];
    private static readonly ImmutableArray<DataLabelPosition> s_point = [DataLabelPosition.Center, DataLabelPosition.Left, DataLabelPosition.Right, DataLabelPosition.Top, DataLabelPosition.Bottom];
    private static readonly ImmutableArray<DataLabelPosition> s_pie = [DataLabelPosition.BestFit, DataLabelPosition.Center, DataLabelPosition.InsideEnd, DataLabelPosition.OutsideEnd];

    /// <summary>Gets what the series of a group of a kind can have.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="isStacked">Whether the series are stacked, also as shares of 100 percent; such series have no trendlines.</param>
    /// <returns>The features.</returns>
    public static ChartSeriesFeatures GetFeatures(ChartGroupKind kind, bool isStacked)
    {
        ChartSeriesFeatures features = kind switch
        {
            ChartGroupKind.Bar => Plane | ChartSeriesFeatures.InvertIfNegative | ChartSeriesFeatures.PictureOptions | ChartSeriesFeatures.Trendlines | ChartSeriesFeatures.DataTable,
            ChartGroupKind.Bar3D => ChartSeriesFeatures.InvertIfNegative | ChartSeriesFeatures.PictureOptions | ChartSeriesFeatures.Shape | ChartSeriesFeatures.DataTable,
            ChartGroupKind.Line => Plane | ChartSeriesFeatures.Marker | ChartSeriesFeatures.Smooth | ChartSeriesFeatures.Trendlines | ChartSeriesFeatures.DataTable,
            ChartGroupKind.Line3D => ChartSeriesFeatures.DataTable,
            ChartGroupKind.Area => Plane | ChartSeriesFeatures.PictureOptions | ChartSeriesFeatures.Trendlines | ChartSeriesFeatures.DataTable,
            ChartGroupKind.Area3D => ChartSeriesFeatures.PictureOptions | ChartSeriesFeatures.DataTable,
            ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie => ChartSeriesFeatures.Explosion,
            ChartGroupKind.Radar => ChartSeriesFeatures.Marker,
            ChartGroupKind.Scatter => Plane | ChartSeriesFeatures.ErrorBarsX | ChartSeriesFeatures.Marker | ChartSeriesFeatures.Smooth | ChartSeriesFeatures.Trendlines,
            ChartGroupKind.Stock => Plane | ChartSeriesFeatures.Marker | ChartSeriesFeatures.Smooth | ChartSeriesFeatures.Trendlines | ChartSeriesFeatures.DataTable,
            ChartGroupKind.Bubble => ChartSeriesFeatures.ErrorBarsX | ChartSeriesFeatures.ErrorBarsY | ChartSeriesFeatures.InvertIfNegative | ChartSeriesFeatures.Bubble3D | ChartSeriesFeatures.PictureOptions | ChartSeriesFeatures.Trendlines,
            _ => ChartSeriesFeatures.None,
        };
        return isStacked ? features & ~ChartSeriesFeatures.Trendlines : features;
    }

    /// <summary>Gets the label positions of a kind (spec 16 section 6.4, matching rule 4). A kind without any puts its labels at a position of its own.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="isStacked">Whether the series are stacked.</param>
    /// <returns>The positions.</returns>
    public static ImmutableArray<DataLabelPosition> GetLabelPositions(ChartGroupKind kind, bool isStacked)
    {
        return kind switch
        {
            ChartGroupKind.Bar => isStacked ? s_stackedBar : s_clusteredBar,
            ChartGroupKind.Line or ChartGroupKind.Scatter or ChartGroupKind.Bubble or ChartGroupKind.Stock => s_point,
            ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.OfPie => s_pie,
            _ => [],
        };
    }

    /// <summary>Gets the number of axes that a group of a kind references.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The smallest and the largest number.</returns>
    public static (int Minimum, int Maximum) GetAxisCount(ChartGroupKind kind)
    {
        return kind switch
        {
            ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie => (0, 0),
            ChartGroupKind.Bar3D or ChartGroupKind.Area3D or ChartGroupKind.Surface => (2, 3),
            ChartGroupKind.Line3D or ChartGroupKind.Surface3D => (3, 3),
            ChartGroupKind.Extended => (0, 3),
            _ => (2, 2),
        };
    }

    public static bool Supports(ChartGroup group, ChartSeriesFeatures feature)
    {
        return (GetFeatures(group.Kind, IsStacked(group)) & feature) == feature;
    }

    /// <summary>Refuses a member that the series of a group cannot have (FR-CHM-042).</summary>
    /// <param name="group">The group, or <see langword="null"/> for a series that has none yet, which can have all.</param>
    /// <param name="feature">The feature.</param>
    /// <param name="member">What the message calls it.</param>
    /// <exception cref="InvalidOperationException">The group does not support the feature; the message names its kind.</exception>
    public static void Require(ChartGroup? group, ChartSeriesFeatures feature, string member)
    {
        if (group is not null && !Supports(group, feature))
        {
            throw new InvalidOperationException("A chart group of the kind " + group.Kind + (IsStacked(group) ? " with stacked series" : string.Empty) + " does not support " + member + ".");
        }
    }

    /// <summary>Refuses a label position that the group does not have (FR-CHM-143).</summary>
    /// <param name="group">The group, or <see langword="null"/>.</param>
    /// <param name="position">The position.</param>
    /// <exception cref="ArgumentException">The group does not have the position.</exception>
    public static void RequireLabelPosition(ChartGroup? group, DataLabelPosition? position)
    {
        if (position is not { } value)
        {
            return;
        }

        ModelProperty.ThrowIfUndefined(value, nameof(position));
        if (group is null)
        {
            return;
        }

        IReadOnlyList<DataLabelPosition> allowed = GetLabelPositions(group.Kind, IsStacked(group));
        foreach (DataLabelPosition candidate in allowed)
        {
            if (candidate == value)
            {
                return;
            }
        }

        string list = allowed.Count == 0 ? "none; leave the position null" : string.Join(", ", allowed);
        throw new ArgumentException("The position " + value + " is not allowed for data labels of a chart group of the kind " + group.Kind + ". Allowed: " + list + ".", nameof(position));
    }

    /// <summary>Tells whether a kind belongs to the pie family.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for pie, doughnut and of-pie groups.</returns>
    internal static bool IsPieFamily(ChartGroupKind kind)
    {
        return kind is ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie;
    }

    internal static bool IsStacked(ChartGroup group)
    {
        ChartGroupDescriptor descriptor = group.Descriptor;
        return descriptor.BarGrouping is BarGrouping.Stacked or BarGrouping.PercentStacked || descriptor.LineGrouping is LineGrouping.Stacked or LineGrouping.PercentStacked;
    }
}
