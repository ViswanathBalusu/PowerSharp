// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>A row of table 5.12: a SMIL transition and the filter of an effect.</summary>
/// <param name="Type">The <c>smil:type</c>.</param>
/// <param name="Subtype">The <c>smil:subtype</c>, or <see langword="null"/> for none.</param>
/// <param name="IsReverse">Whether <c>smil:direction</c> is <c>reverse</c>.</param>
/// <param name="Kind">The filter.</param>
/// <param name="Parameter">Its parameter, or <see langword="null"/>.</param>
/// <param name="Spokes">The spokes of a wheel, or <see langword="null"/>.</param>
internal sealed record TransitionFilterRow(string Type, string? Subtype, bool IsReverse, FilterKind Kind, FilterParameter? Parameter = null, int? Spokes = null)
{
    /// <summary>Makes the filter.</summary>
    /// <returns>The filter.</returns>
    public FilterSpec ToFilter()
    {
        return FilterSpec.Create(Kind, Parameter, Spokes);
    }
}

/// <summary>The filters of effects as SMIL transitions (spec 23 table 5.12, FR-ODP-294, FR-ODP-386), as LibreOffice writes them for each filter of PowerPoint.</summary>
internal static class TransitionFilterTable
{
    // The first row of a filter is what is written; the others are read only.
    private static readonly TransitionFilterRow[] s_rows =
    [
        new("barnDoorWipe", "horizontal", true, FilterKind.Barn, FilterParameter.InHorizontal),
        new("barnDoorWipe", "horizontal", false, FilterKind.Barn, FilterParameter.OutHorizontal),
        new("barnDoorWipe", "vertical", true, FilterKind.Barn, FilterParameter.InVertical),
        new("barnDoorWipe", "vertical", false, FilterKind.Barn, FilterParameter.OutVertical),
        new("blindsWipe", "horizontal", false, FilterKind.Blinds, FilterParameter.Horizontal),
        new("blindsWipe", "vertical", false, FilterKind.Blinds, FilterParameter.Vertical),
        new("irisWipe", "rectangle", true, FilterKind.Box, FilterParameter.In),
        new("irisWipe", "rectangle", false, FilterKind.Box, FilterParameter.Out),
        new("checkerBoardWipe", "across", false, FilterKind.Checkerboard, FilterParameter.Across),
        new("checkerBoardWipe", "down", false, FilterKind.Checkerboard, FilterParameter.Down),
        new("ellipseWipe", "horizontal", true, FilterKind.Circle, FilterParameter.In),
        new("ellipseWipe", "horizontal", false, FilterKind.Circle, FilterParameter.Out),
        new("ellipseWipe", "circle", true, FilterKind.Circle, FilterParameter.In),
        new("ellipseWipe", "circle", false, FilterKind.Circle, FilterParameter.Out),
        new("irisWipe", "diamond", true, FilterKind.Diamond, FilterParameter.In),
        new("irisWipe", "diamond", false, FilterKind.Diamond, FilterParameter.Out),
        new("dissolve", null, false, FilterKind.Dissolve),
        new("fade", "crossfade", false, FilterKind.Fade),
        new("fourBoxWipe", "cornersIn", false, FilterKind.Plus, FilterParameter.In),
        new("fourBoxWipe", "cornersIn", true, FilterKind.Plus, FilterParameter.Out),
        new("randomBarWipe", "horizontal", false, FilterKind.RandomBar, FilterParameter.Horizontal),
        new("randomBarWipe", "vertical", false, FilterKind.RandomBar, FilterParameter.Vertical),
        new("slideWipe", "fromTop", false, FilterKind.Slide, FilterParameter.FromTop),
        new("slideWipe", "fromBottom", false, FilterKind.Slide, FilterParameter.FromBottom),
        new("slideWipe", "fromLeft", false, FilterKind.Slide, FilterParameter.FromLeft),
        new("slideWipe", "fromRight", false, FilterKind.Slide, FilterParameter.FromRight),
        new("pushWipe", "fromTop", false, FilterKind.Slide, FilterParameter.FromTop),
        new("pushWipe", "fromBottom", false, FilterKind.Slide, FilterParameter.FromBottom),
        new("pushWipe", "fromLeft", false, FilterKind.Slide, FilterParameter.FromLeft),
        new("pushWipe", "fromRight", false, FilterKind.Slide, FilterParameter.FromRight),
        new("waterfallWipe", "horizontalRight", false, FilterKind.Strips, FilterParameter.DownLeft),
        new("waterfallWipe", "horizontalLeft", false, FilterKind.Strips, FilterParameter.DownRight),
        new("waterfallWipe", "horizontalLeft", true, FilterKind.Strips, FilterParameter.UpLeft),
        new("waterfallWipe", "horizontalRight", true, FilterKind.Strips, FilterParameter.UpRight),
        new("fanWipe", "centerTop", false, FilterKind.Wedge),
        new("pinWheelWipe", "oneBlade", false, FilterKind.Wheel, null, 1),
        new("pinWheelWipe", "twoBladeVertical", false, FilterKind.Wheel, null, 2),
        new("pinWheelWipe", "threeBlade", false, FilterKind.Wheel, null, 3),
        new("pinWheelWipe", "fourBlade", false, FilterKind.Wheel, null, 4),
        new("pinWheelWipe", "eightBlade", false, FilterKind.Wheel, null, 8),
        new("barWipe", "leftToRight", false, FilterKind.Wipe, FilterParameter.Left),
        new("barWipe", "leftToRight", true, FilterKind.Wipe, FilterParameter.Right),
        new("barWipe", "topToBottom", false, FilterKind.Wipe, FilterParameter.Up),
        new("barWipe", "topToBottom", true, FilterKind.Wipe, FilterParameter.Down),
    ];

    /// <summary>Gets the rows.</summary>
    public static IReadOnlyList<TransitionFilterRow> Rows => s_rows;

    /// <summary>Finds the filter of a SMIL transition.</summary>
    /// <param name="type">The <c>smil:type</c>, or <see langword="null"/>.</param>
    /// <param name="subtype">The <c>smil:subtype</c>, or <see langword="null"/>.</param>
    /// <param name="isReverse">Whether the direction is reversed.</param>
    /// <param name="isExact">Whether the table has just this transition; otherwise the row is the nearest of the same type.</param>
    /// <returns>The row, or <see langword="null"/> when the table does not have the type.</returns>
    public static TransitionFilterRow? Find(string? type, string? subtype, bool isReverse, out bool isExact)
    {
        TransitionFilterRow? nearest = null;
        foreach (TransitionFilterRow row in s_rows)
        {
            if (!string.Equals(row.Type, type, StringComparison.Ordinal))
            {
                continue;
            }

            bool isSameSubtype = string.Equals(row.Subtype, subtype, StringComparison.Ordinal);
            if (isSameSubtype && row.IsReverse == isReverse)
            {
                isExact = true;
                return row;
            }

            if (nearest is null || (isSameSubtype && !string.Equals(nearest.Subtype, subtype, StringComparison.Ordinal)))
            {
                nearest = row;
            }
        }

        isExact = false;
        return nearest;
    }

    /// <summary>Finds the SMIL transition of a filter.</summary>
    /// <param name="filter">The filter.</param>
    /// <param name="isExact">Whether it shows the same; otherwise the row is the nearest.</param>
    /// <returns>The row.</returns>
    public static TransitionFilterRow Find(FilterSpec? filter, out bool isExact)
    {
        FilterKind kind = filter?.Kind ?? FilterKind.None;
        TransitionFilterRow? nearest = null;
        foreach (TransitionFilterRow row in s_rows)
        {
            if (row.Kind != kind)
            {
                continue;
            }

            if (row.Parameter == filter!.Parameter && row.Spokes == filter.Spokes)
            {
                isExact = filter.IsSupported && filter.Items.Count == 1;
                return row;
            }

            // Of the wheels, the one with the most spokes that the filter has.
            if (nearest is null || (row.Spokes is { } spokes && filter.Spokes >= spokes))
            {
                nearest = row;
            }
        }

        isExact = false;
        return nearest ?? Array.Find(s_rows, row => row.Kind == (kind is FilterKind.Image or FilterKind.Pixelate ? FilterKind.Dissolve : FilterKind.Fade))!;
    }
}
