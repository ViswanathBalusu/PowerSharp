// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Checks which axes the groups and the axes refer to, and repairs what cannot be drawn (SR-CHM-033, FR-CHM-101, spec 16 section 6.5): a role without an axis gets the first axis of its kind, or a new deleted axis. Every repair is
/// reported with PS1604.
/// </summary>
/// <remarks>Office writes a third <c>c:axId</c> with the value 0 in <c>c:bar3DChart</c> and <c>c:area3DChart</c> without a series axis. It names no axis, and it is no error.</remarks>
internal static class AxisReferenceResolver
{
    /// <summary>Repairs the axes of a plot area that was read.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="plotArea">The plot area.</param>
    public static void Resolve(ChartReadContext content, PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(plotArea);
        RepairIds(content, plotArea);
        for (int i = 0; i < plotArea.GroupList.Count; i++)
        {
            RepairGroup(content, plotArea, plotArea.GroupList[i], i);
        }

        RepairCrossings(content, plotArea);
    }

    // The references go to the first axis with the ID.
    private static void RepairIds(ChartReadContext content, PlotArea plotArea)
    {
        var used = new HashSet<uint>();
        for (int i = 0; i < plotArea.AxisList.Count; i++)
        {
            ChartAxis axis = plotArea.AxisList[i];
            if (!used.Add(axis.Id))
            {
                axis.LoadId(GetNewId(plotArea));
                _ = used.Add(axis.Id);
                Report(content, i, axis, "c:axId");
            }
        }
    }

    private static void RepairGroup(ChartReadContext content, PlotArea plotArea, ChartGroup group, int position)
    {
        (int minimum, int maximum) = ChartKindCapabilities.GetAxisCount(group.Kind);
        if (maximum == 0)
        {
            return;
        }

        ImmutableArray<uint> ids = group.AxisIds;
        bool isXy = group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
        var roles = new ChartAxis?[maximum];
        bool isValid = ids.Length >= minimum && ids.Length <= maximum;
        foreach (uint id in ids)
        {
            if (plotArea.FindAxis(id) is { } axis)
            {
                int role = FindRole(axis, roles, isXy);
                if (role < 0)
                {
                    isValid = false;
                }
                else
                {
                    roles[role] = axis;
                }
            }
            else if (id != 0 || minimum == maximum)
            {
                isValid = false;
            }
        }

        if (isValid && roles.Take(minimum).All(static axis => axis is not null))
        {
            return;
        }

        for (int role = 0; role < minimum; role++)
        {
            roles[role] ??= FindFree(plotArea, roles, role, isXy) ?? AddAxis(plotArea, role, isXy);
        }

        group.AxisIds = [.. roles.OfType<ChartAxis>().Select(static axis => axis.Id)];
        content.Report(
            ChartDiagnostics.DanglingAxisReference,
            string.Create(CultureInfo.InvariantCulture, $"{PlotAreaReader.Path}/c:{ChartGroupReader.GetElementName(group.Kind)}[{position + 1}]/c:axId"));
    }

    // The roles are the category axis, the value axis and the series axis. Both axes of scatter and bubble charts are value axes, in the order of the file.
    private static int FindRole(ChartAxis axis, ChartAxis?[] roles, bool isXy)
    {
        if (roles.Contains(axis))
        {
            return -1;
        }

        for (int role = 0; role < roles.Length; role++)
        {
            if (roles[role] is null && Fits(axis, role, isXy))
            {
                return role;
            }
        }

        return -1;
    }

    private static bool Fits(ChartAxis axis, int role, bool isXy)
    {
        return role switch
        {
            0 when !isXy => axis.Kind is AxisKind.Category or AxisKind.Date,
            0 or 1 => axis.Kind == AxisKind.Value,
            _ => axis.Kind == AxisKind.Series,
        };
    }

    private static ChartAxis? FindFree(PlotArea plotArea, ChartAxis?[] roles, int role, bool isXy)
    {
        foreach (ChartAxis axis in plotArea.AxisList)
        {
            if (Fits(axis, role, isXy) && !roles.Contains(axis))
            {
                return axis;
            }
        }

        return null;
    }

    private static ChartAxis AddAxis(PlotArea plotArea, int role, bool isXy)
    {
        AxisKind kind = role switch
        {
            0 when !isXy => AxisKind.Category,
            0 or 1 => AxisKind.Value,
            _ => AxisKind.Series,
        };
        var axis = new ChartAxis(GetNewId(plotArea), kind) { IsDeleted = true, Position = role == 1 ? AxisPosition.Left : AxisPosition.Bottom };
        plotArea.AxisList.AttachLastForRead(axis);
        return axis;
    }

    // c:crossAx is required and names another axis: the value axis of the group for a category axis, the category axis for a value axis.
    private static void RepairCrossings(ChartReadContext content, PlotArea plotArea)
    {
        // A partner that has to be added comes behind the axes of the file, and crosses the axis that it was added for.
        for (int i = 0; i < plotArea.AxisList.Count; i++)
        {
            ChartAxis axis = plotArea.AxisList[i];
            if (axis.CrossAxisId is { } id && id != axis.Id && plotArea.FindAxis(id) is not null)
            {
                continue;
            }

            ChartAxis? partner = FindPartner(plotArea, axis);
            if (partner is null)
            {
                partner = AddAxis(plotArea, axis.Kind == AxisKind.Value ? 0 : 1, isXy: false);
                partner.CrossAxisId = axis.Id;
            }

            axis.CrossAxisId = partner.Id;
            Report(content, i, axis, "c:crossAx");
        }
    }

    private static ChartAxis? FindPartner(PlotArea plotArea, ChartAxis axis)
    {
        foreach (ChartGroup group in plotArea.GroupList)
        {
            if (group.AxisIds.Contains(axis.Id))
            {
                bool isXy = group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
                if (group.Axes.FirstOrDefault(other => !ReferenceEquals(other, axis) && (isXy || CanCross(axis, other))) is { } own)
                {
                    return own;
                }
            }
        }

        return plotArea.AxisList.FirstOrDefault(other => CanCross(axis, other));
    }

    private static bool CanCross(ChartAxis axis, ChartAxis other)
    {
        return axis.Kind == AxisKind.Value ? other.Kind is AxisKind.Category or AxisKind.Date : other.Kind == AxisKind.Value;
    }

    private static uint GetNewId(PlotArea plotArea)
    {
        uint largest = plotArea.AxisList.Max(static axis => (uint?)axis.Id) ?? 0;
        if (largest < uint.MaxValue)
        {
            return largest + 1;
        }

        uint free = 1;
        while (plotArea.FindAxis(free) is not null)
        {
            free++;
        }

        return free;
    }

    private static void Report(ChartReadContext content, int position, ChartAxis axis, string element)
    {
        string name = axis.Kind switch
        {
            AxisKind.Category => "c:catAx",
            AxisKind.Date => "c:dateAx",
            AxisKind.Series => "c:serAx",
            _ => "c:valAx",
        };
        content.Report(ChartDiagnostics.DanglingAxisReference, string.Create(CultureInfo.InvariantCulture, $"{PlotAreaReader.Path}/{name}[{position + 1}]/{element}"));
    }
}
