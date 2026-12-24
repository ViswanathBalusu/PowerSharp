// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>
/// Gives a table that was read from its shapes the table style that the DrawingML of the group names (FR-PPT-302). What the style says is taken out of the cells, so that only the
/// formatting that differs from it stays direct.
/// </summary>
/// <remarks>The DrawingML itself does not count here, because the shapes were changed after it was written; its style still says how the table was made.</remarks>
internal static class TableStyleBinder
{
    // Colors of the binary format are whole bytes, and a tinted theme color is rounded more than once on its way there.
    private const int ColorTolerance = 8;

    // A line that names no width has 0.75 points.
    private static readonly Length s_defaultWidth = new(DrawingDefaults.LineWidth);

    private static readonly CellEdge[] s_edges = [CellEdge.Left, CellEdge.Top, CellEdge.Right, CellEdge.Bottom];

    /// <summary>Binds the table. A style that neither the presentation nor the built-in list defines is not used.</summary>
    /// <param name="table">The table with the formatting of its shapes. It has to be on its page.</param>
    /// <param name="named">The table that the DrawingML describes.</param>
    /// <returns><see langword="true"/> when the table has the style now.</returns>
    internal static bool Bind(Table table, Table named)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(named);
        if (TableStyleResolver.PageOf(table) is not { } page || !IsDefined(named.Style, page.HomePresentation))
        {
            return false;
        }

        EffectiveTheme theme = page.GetEffectiveTheme();
        List<TextState> texts = ReadTexts(table);
        var cells = new List<(TableCell Cell, Fill? Fill, LineProperties?[] Borders)>();
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
            {
                CellFormat? format = cell.FormatOrNull;
                cells.Add((cell, format?.Fill, [.. Array.ConvertAll(s_edges, edge => format?.GetDeclaredBorder(edge))]));
                if (format is not null)
                {
                    format.Fill = null;
                    foreach (CellEdge edge in s_edges)
                    {
                        format.SetDeclaredBorder(edge, null);
                    }
                }
            }
        }

        table.Style = named.Style;
        table.Options = named.Options;

        // First the format that the style gives every cell, then the differences, because each of them changes what its neighbors resolve to.
        var styles = new List<EffectiveCellFormat>(cells.Count);
        foreach ((TableCell cell, _, _) in cells)
        {
            styles.Add(table.GetEffectiveCellFormat(cell.RowIndex, cell.ColumnIndex));
        }

        for (int i = 0; i < cells.Count; i++)
        {
            (TableCell cell, Fill? fill, LineProperties?[] borders) = cells[i];
            EffectiveCellFormat style = styles[i];
            if (!cell.MergeState.IsContinuation && !IsSame(fill ?? Fill.None, style.Fill.Value, theme))
            {
                cell.Format.Fill = fill ?? Fill.None;
            }

            LineProperties?[] standard = [style.BorderLeft.Value, style.BorderTop.Value, style.BorderRight.Value, style.BorderBottom.Value];
            for (int e = 0; e < s_edges.Length; e++)
            {
                if (!IsSame(borders[e], standard[e], theme))
                {
                    cell.Format.SetDeclaredBorder(s_edges[e], borders[e] ?? new LineProperties(fill: Fill.None));
                }
            }
        }

        foreach (TextState text in texts)
        {
            text.Reduce(theme);
        }

        return true;
    }

    private static bool IsDefined(TableStyleReference style, Presentation presentation)
    {
        return style switch
        {
            BuiltInTableStyleReference => true,
            TableStyleIdReference { StyleId: var id } => presentation.TableStyles.Find(id) is not null || BuiltInTableStyleCatalog.Find(id) is not null,
            _ => false,
        };
    }

    private static List<TextState> ReadTexts(Table table)
    {
        var result = new List<TextState>();
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
            {
                foreach (Paragraph paragraph in cell.TextBody?.Paragraphs ?? (IReadOnlyList<Paragraph>)[])
                {
                    foreach (InlineItem item in paragraph.Items)
                    {
                        switch (item)
                        {
                            case Run run:
                                result.Add(new TextState(run.Properties, run.GetEffective));
                                break;
                            case TextField field:
                                result.Add(new TextState(field.Properties, field.GetEffective));
                                break;
                            case LineBreak lineBreak:
                                result.Add(new TextState(lineBreak.Properties, lineBreak.GetEffective));
                                break;
                            default:
                                break;
                        }
                    }

                    result.Add(new TextState(paragraph.EndProperties, paragraph.GetEffectiveEndProperties));
                }
            }
        }

        return result;
    }

    private static bool IsSame(LineProperties? binary, LineProperties? style, EffectiveTheme theme)
    {
        bool isVisible = binary?.Fill is not null and not NoFill;
        if (isVisible != style?.Fill is not null and not NoFill)
        {
            return false;
        }

        return !isVisible
            || (IsSame(binary!.Fill!, style!.Fill!, theme)
                && (binary.Width ?? s_defaultWidth) == (style.Width ?? s_defaultWidth)
                && (binary.Compound ?? CompoundLine.Single) == (style.Compound ?? CompoundLine.Single)
                && (binary.Dash ?? LineDash.Solid) == (style.Dash ?? LineDash.Solid));
    }

    // Shades and pictures are near ones in the binary format, so the kind has to do for them.
    private static bool IsSame(Fill binary, Fill style, EffectiveTheme theme)
    {
        return (binary, style) switch
        {
            (SolidFill before, SolidFill after) => IsSame(Quantization.ToRgb24(theme.Resolve(before.Color)), Quantization.ToRgb24(theme.Resolve(after.Color))),
            _ => binary.GetType() == style.GetType(),
        };
    }

    /// <summary>Compares two solid colors with the tolerance of the format.</summary>
    /// <param name="a">The one color.</param>
    /// <param name="b">The other color.</param>
    /// <returns><see langword="true"/> when both can come from one color.</returns>
    internal static bool IsSame(Rgb24 a, Rgb24 b)
    {
        return Math.Abs(a.R - b.R) <= ColorTolerance && Math.Abs(a.G - b.G) <= ColorTolerance && Math.Abs(a.B - b.B) <= ColorTolerance;
    }

    // The look of some characters before the table had its style.
    private sealed class TextState(RunProperties properties, Func<EffectiveRunProperties> resolve)
    {
        private readonly EffectiveRunProperties _before = resolve();
        private readonly TextFont? _latin = properties.Latin;

        internal void Reduce(EffectiveTheme theme)
        {
            Fill? fill = properties.Fill;
            properties.Bold = null;
            properties.Italic = null;
            properties.Fill = null;
            properties.Latin = null;
            EffectiveRunProperties now = resolve();
            if (now.Bold != _before.Bold)
            {
                properties.Bold = _before.Bold;
            }

            if (now.Italic != _before.Italic)
            {
                properties.Italic = _before.Italic;
            }

            if (!IsSame(_before.Fill, now.Fill, theme))
            {
                properties.Fill = fill ?? _before.Fill;
            }

            if (!string.Equals(now.Latin.Typeface, _before.Latin.Typeface, StringComparison.OrdinalIgnoreCase))
            {
                properties.Latin = _latin ?? _before.Latin.Declared;
            }
        }
    }
}
