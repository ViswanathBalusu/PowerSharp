// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Charts;

/// <summary>The rules R1 to R7 for the groups of one plot area (spec 16 section 6.5). Every edit asks here; reading a file does not (FR-CHM-245).</summary>
internal static class ChartCombinationRules
{
    /// <summary>A rule that a request breaks.</summary>
    /// <param name="Rule">The rule.</param>
    /// <param name="Conflicting">The kind of the group in the way, or <see langword="null"/>.</param>
    internal readonly record struct Violation(ChartCombinationRule Rule, ChartGroupKind? Conflicting);

    /// <summary>Tells whether a series can join a group instead of getting one of its own.</summary>
    /// <param name="group">The group.</param>
    /// <param name="requested">A group as the series needs it.</param>
    /// <returns>The answer.</returns>
    public static bool CanJoin(ChartGroup group, ChartGroup requested)
    {
        return group.Kind == requested.Kind && (group, requested) switch
        {
            // The shape is one of the series.
            (BarChartGroup one, BarChartGroup other) => one.Direction == other.Direction && one.Grouping == other.Grouping,
            (LineChartGroup one, LineChartGroup other) => one.Grouping == other.Grouping,
            (AreaChartGroup one, AreaChartGroup other) => one.Grouping == other.Grouping,
            (OfPieChartGroup one, OfPieChartGroup other) => one.OfPieType == other.OfPieType,
            (RadarChartGroup one, RadarChartGroup other) => one.Style == RadarStyle.Filled == (other.Style == RadarStyle.Filled),
            (SurfaceChartGroup one, SurfaceChartGroup other) => one.Wireframe == other.Wireframe,
            (ExtendedChartGroup one, ExtendedChartGroup other) => one.Layout == other.Layout,
            _ => true,
        };
    }

    /// <summary>Checks a request.</summary>
    /// <param name="existing">The groups that stay.</param>
    /// <param name="requested">A group as the series needs it.</param>
    /// <param name="axisGroup">The axes that the series is to be on.</param>
    /// <returns>The first rule that is broken, or <see langword="null"/>.</returns>
    public static Violation? Find(IReadOnlyList<ChartGroup> existing, ChartGroup requested, AxisGroup axisGroup)
    {
        ChartGroupKind kind = requested.Kind;
        ChartGroup? other = existing.FirstOrDefault(group => !CanJoin(group, requested));

        // R2
        if (kind == ChartGroupKind.Extended || existing.Any(static group => group.Kind == ChartGroupKind.Extended))
        {
            return other is null && axisGroup == AxisGroup.Primary ? null : new Violation(ChartCombinationRule.ExtendedNotCombinable, other?.Kind);
        }

        // R1
        if (other is not null && (Is3D(kind) || existing.Any(static group => Is3D(group.Kind))))
        {
            return new Violation(ChartCombinationRule.Mixed2DAnd3D, (Is3D(kind) ? other : existing.First(static group => Is3D(group.Kind))).Kind);
        }

        // R3, R4, R5
        foreach (ChartGroup group in existing)
        {
            if (CanJoin(group, requested))
            {
                continue;
            }

            if (IsAlone(kind) || IsAlone(group.Kind))
            {
                return new Violation(ChartCombinationRule.TypeNotCombinable, group.Kind);
            }

            if (HasOwnAxes(kind) || HasOwnAxes(group.Kind))
            {
                return new Violation(ChartCombinationRule.AxesNotCombinable, group.Kind);
            }
        }

        // The secondary axes stand beside primary ones.
        if (axisGroup == AxisGroup.Secondary
            && ((ChartKindCapabilities.GetFeatures(kind, isStacked: false) & ChartSeriesFeatures.SecondaryAxis) == 0 || !existing.Any(static group => group.AxisGroup == AxisGroup.Primary)))
        {
            return new Violation(ChartCombinationRule.AxesNotCombinable, null);
        }

        return FindStockViolation(existing, kind, axisGroup) ?? FindAxisViolation(existing, requested, axisGroup);
    }

    /// <summary>Refuses a request that breaks a rule.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="existing">The groups that stay.</param>
    /// <param name="requested">A group as the series needs it.</param>
    /// <param name="type">The type that was asked for.</param>
    /// <param name="axisGroup">The axes that the series is to be on.</param>
    /// <exception cref="ChartCombinationException">A rule is broken.</exception>
    public static void Require(Chart chart, IReadOnlyList<ChartGroup> existing, ChartGroup requested, ChartType type, AxisGroup axisGroup)
    {
        if (Find(existing, requested, axisGroup) is { } violation)
        {
            var exception = new ChartCombinationException(violation.Rule, type, violation.Conflicting);
            chart.Data.Reporter.ReportAndThrow(
                new Diagnostic { Code = exception.Code, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.Compatibility, Message = exception.Message },
                exception);
        }
    }

    // R6: prices alone, or the volume as bars on the primary axes and the prices on the secondary ones.
    private static Violation? FindStockViolation(IReadOnlyList<ChartGroup> existing, ChartGroupKind kind, AxisGroup axisGroup)
    {
        ChartGroup? stock = existing.FirstOrDefault(static group => group.Kind == ChartGroupKind.Stock);
        if (kind != ChartGroupKind.Stock && stock is null)
        {
            return null;
        }

        foreach (ChartGroup group in existing)
        {
            if (group.Kind is not (ChartGroupKind.Stock or ChartGroupKind.Bar) || (group.Kind == ChartGroupKind.Bar && group.AxisGroup != AxisGroup.Primary))
            {
                return new Violation(ChartCombinationRule.TypeNotCombinable, group.Kind);
            }
        }

        bool isAllowed = kind == ChartGroupKind.Stock
            ? existing.Count == 0 || axisGroup == (existing.Any(static group => group.Kind == ChartGroupKind.Bar) ? AxisGroup.Secondary : AxisGroup.Primary)
            : kind == ChartGroupKind.Bar && axisGroup == AxisGroup.Primary && stock!.AxisGroup == AxisGroup.Secondary;
        return isAllowed ? null : new Violation(ChartCombinationRule.TypeNotCombinable, (stock ?? existing[0]).Kind);
    }

    // R7
    private static Violation? FindAxisViolation(IReadOnlyList<ChartGroup> existing, ChartGroup requested, AxisGroup axisGroup)
    {
        foreach (ChartGroup group in existing)
        {
            if (group.AxisGroup != axisGroup)
            {
                continue;
            }

            // A file can have a third pair of axes. The group that an edit asks for is not in the plot area and takes the axes that are there.
            if (requested.Parent is PlotArea && !requested.AxisIds.IsEmpty && !group.AxisIds.Any(requested.AxisIds.Contains))
            {
                return new Violation(ChartCombinationRule.TooManyAxisGroups, group.Kind);
            }

            if (group.Kind == ChartGroupKind.Scatter != (requested.Kind == ChartGroupKind.Scatter))
            {
                return new Violation(ChartCombinationRule.AxesNotCombinable, group.Kind);
            }

            if (group.Kind == requested.Kind && !CanJoin(group, requested))
            {
                return new Violation(ChartCombinationRule.TooManyAxisGroups, group.Kind);
            }
        }

        return null;
    }

    private static bool Is3D(ChartGroupKind kind)
    {
        return kind is ChartGroupKind.Bar3D or ChartGroupKind.Line3D or ChartGroupKind.Area3D or ChartGroupKind.Pie3D or ChartGroupKind.Surface3D;
    }

    private static bool IsAlone(ChartGroupKind kind)
    {
        return kind is ChartGroupKind.Bubble or ChartGroupKind.Surface;
    }

    private static bool HasOwnAxes(ChartGroupKind kind)
    {
        return kind == ChartGroupKind.Radar || ChartKindCapabilities.IsPieFamily(kind);
    }
}
