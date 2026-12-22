// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Tables.Effective;

/// <summary>The effective text box of a cell: the values that <c>a:tcPr</c> declares or the schema defaults (FR-TBL-084).</summary>
internal readonly record struct EffectiveCellBox(
    EffectiveValue<Length> MarginLeft,
    EffectiveValue<Length> MarginRight,
    EffectiveValue<Length> MarginTop,
    EffectiveValue<Length> MarginBottom,
    EffectiveValue<TextAnchor> Anchor,
    EffectiveValue<bool> AnchorCenter,
    EffectiveValue<VerticalTextKind> Vertical,
    EffectiveValue<TextHorizontalOverflow> HorizontalOverflow);

/// <summary>
/// Resolves margins, anchor, anchor centring, text direction and horizontal overflow of a cell from the cell, else the built-in defaults: a table style defines none
/// of them (FR-TBL-084).
/// </summary>
internal static class CellBoxResolver
{
    /// <summary>Resolves the text box of a cell. Nothing is created or recorded.</summary>
    internal static EffectiveCellBox Resolve(TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        CellFormat? format = cell.FormatOrNull;

        // A token of a file that the schema does not list is not a value to lay out with: the default applies.
        TextAnchor? anchor = format?.Anchor is TextAnchor.Unknown ? null : format?.Anchor;
        VerticalTextKind? vertical = format?.Vertical is VerticalTextKind.Unknown ? null : format?.Vertical;
        TextHorizontalOverflow? overflow = format?.HorizontalOverflow is TextHorizontalOverflow.Unknown ? null : format?.HorizontalOverflow;
        return new EffectiveCellBox(
            Value(format, format?.MarginLeft, CellFormat.DefaultHorizontalMargin),
            Value(format, format?.MarginRight, CellFormat.DefaultHorizontalMargin),
            Value(format, format?.MarginTop, CellFormat.DefaultVerticalMargin),
            Value(format, format?.MarginBottom, CellFormat.DefaultVerticalMargin),
            Value(format, anchor, CellFormat.DefaultAnchor),
            Value(format, format?.AnchorCenter, CellFormat.DefaultAnchorCenter),
            Value(format, vertical, CellFormat.DefaultVertical),
            Value(format, overflow, CellFormat.DefaultHorizontalOverflow));
    }

    private static EffectiveValue<T> Value<T>(CellFormat? format, T? declared, T fallback)
        where T : struct
    {
        return declared is { } value
            ? new EffectiveValue<T>(value, SourceLevel.Declared, format)
            : new EffectiveValue<T>(fallback, SourceLevel.BuiltInDefault, null);
    }
}
