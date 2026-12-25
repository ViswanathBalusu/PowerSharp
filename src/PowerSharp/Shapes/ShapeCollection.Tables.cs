// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Shapes;

// The factories of tables (spec 13 section 6.11, FR-TBL-100, FR-TBL-153, IR-TBL-001). Each is one change, as the other factories; a fit follows as changes of its own.
public sealed partial class ShapeCollection
{
    /// <summary>
    /// Adds an empty table in front of every other shape of this collection, as PowerPoint makes it: with equal columns, rows for one line of text, the default table style of the presentation, a header row
    /// and banded rows.
    /// </summary>
    /// <param name="rows">The number of rows, at least 1.</param>
    /// <param name="columns">The number of columns, at least 1.</param>
    /// <param name="bounds">The frame, or <see langword="null"/> for the middle of the slide. A width of zero is two thirds of the slide, a height of zero that of rows with one line of text. Rows grow with
    /// their text, so a table can become higher.</param>
    /// <param name="options">The style and the other options, or <see langword="null"/> for the default ones.</param>
    /// <returns>The new table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A number is less than 1, or the bounds have a negative size or are outside the coordinate range of a slide.</exception>
    /// <exception cref="ArgumentException">The options have another number of column widths than columns, a width that is not positive, an inline style, or a fit mode without layout services.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table exceeds the limits of rows, columns or cells.</exception>
    public Table AddTable(int rows, int columns, Rect2D? bounds = null, AddTableOptions? options = null)
    {
        return InsertTable(Count, rows, columns, bounds, options);
    }

    /// <summary>
    /// Adds an empty table in a built-in style of PowerPoint in the middle of the slide; otherwise it is <see cref="AddTable(int, int, Rect2D?, AddTableOptions?)"/>, whose options also take a style.
    /// </summary>
    /// <param name="rows">The number of rows, at least 1.</param>
    /// <param name="columns">The number of columns, at least 1.</param>
    /// <param name="style">The style.</param>
    /// <returns>The new table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A number is less than 1, or the style is not a member of the enumeration.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table exceeds the limits of rows, columns or cells.</exception>
    public Table AddTable(int rows, int columns, BuiltInTableStyle style)
    {
        return InsertTable(Count, rows, columns, null, new AddTableOptions { Style = new BuiltInTableStyleReference(style) });
    }

    /// <summary>Adds a table with a text in each cell; otherwise it is <see cref="AddTable(int, int, Rect2D?, AddTableOptions?)"/>. The first row is the header unless the options say otherwise.</summary>
    /// <param name="data">The rows. The longest one gives the number of columns; missing and <see langword="null"/> texts leave the cell empty. A line feed starts a new paragraph.</param>
    /// <param name="bounds">The frame, or <see langword="null"/> for the middle of the slide.</param>
    /// <param name="options">The style and the other options, or <see langword="null"/> for the default ones.</param>
    /// <returns>The new table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> or one of its rows is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">There is no row or no column, a text has a character that a paragraph cannot hold, or the options are wrong, as for an empty table.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The bounds have a negative size or are outside the coordinate range of a slide.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table exceeds the limits of rows, columns or cells.</exception>
    public Table AddTableFromData(IReadOnlyList<IReadOnlyList<string?>> data, Rect2D? bounds = null, AddTableOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        foreach (IReadOnlyList<string?> row in data)
        {
            ArgumentNullException.ThrowIfNull(row, nameof(data));
        }

        int columns = data.Count == 0 ? 0 : data.Max(static row => row.Count);
        return columns == 0
            ? throw new ArgumentException("A table needs at least one row and one column.", nameof(data))
            : InsertTable(Count, data.Count, columns, bounds, options, data);
    }

    /// <summary>Inserts an empty table at <paramref name="index"/>; otherwise it is <see cref="AddTable(int, int, Rect2D?, AddTableOptions?)"/>.</summary>
    /// <param name="index">The z position, from 0 (backmost) to <see cref="ModelCollection{T}.Count"/> (frontmost) inclusive.</param>
    /// <param name="rows">The number of rows, at least 1.</param>
    /// <param name="columns">The number of columns, at least 1.</param>
    /// <param name="bounds">The frame, or <see langword="null"/> for the middle of the slide.</param>
    /// <param name="options">The style and the other options, or <see langword="null"/> for the default ones.</param>
    /// <returns>The new table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside its range, a number is less than 1, or the bounds have a negative size or are outside the coordinate range of a slide.</exception>
    /// <exception cref="ArgumentException">The options have another number of column widths than columns, a width that is not positive, an inline style, or a fit mode without layout services.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table exceeds the limits of rows, columns or cells.</exception>
    public Table InsertTable(int index, int rows, int columns, Rect2D? bounds = null, AddTableOptions? options = null)
    {
        return InsertTable(index, rows, columns, bounds, options, null);
    }

    private Table InsertTable(int index, int rows, int columns, Rect2D? bounds, AddTableOptions? options, IReadOnlyList<IReadOnlyList<string?>>? data)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        options ??= AddTableOptions.Default;
        ModelProperty.ThrowIfUndefined(options.Fit, nameof(options));
        if (options.ColumnWidths is { } given && (given.Count != columns || given.Any(static width => width <= Length.Zero)))
        {
            throw new ArgumentException("The column widths are positive, one for each column.", nameof(options));
        }

        var fitter = options.Layout.TableFit as ITableAutoFitter;
        if (options.Fit != TableFitMode.None && fitter is null)
        {
            throw new ArgumentException("The fit mode needs AddTableOptions.Layout: RenderingLayoutServices.Default of the package PowerSharp.Rendering.", nameof(options));
        }

        if (bounds is { } frame)
        {
            _ = CreateFrame(frame, null, null, nameof(bounds));
        }

        new Table().CheckTableSize(rows, columns);
        Presentation? presentation = FindPresentation();
        Rect2D area = TableFactory.GetBounds(bounds, rows, presentation);
        Table table = TableFactory.Create(options.ColumnWidths ?? TableFactory.Share(area.Width, columns), TableFactory.Share(area.Height, rows), area.Location, presentation);
        table.Style = options.Style ?? (presentation is null ? new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1) : TableStyleResolver.DefaultReference(presentation.TableStyles));
        table.Options = options.Options;
        for (int r = 0; r < (data?.Count ?? 0); r++)
        {
            for (int c = 0; c < data![r].Count; c++)
            {
                if (!string.IsNullOrEmpty(data[r][c]))
                {
                    table.SetText(r, c, data[r][c]!);
                }
            }
        }

        if (options.Fit == TableFitMode.None)
        {
            return InsertNew(index, table, "Table");
        }

        // Not in one batch: a fit measures the layout, which a batch forbids.
        _ = InsertNew(index, table, "Table");
        Length? height = bounds is { } limit && limit.Height > Length.Zero ? limit.Height : null;
        _ = TableFactory.Fit(table, options.Fit, fitter!, height, presentation?.SlideSize.Height ?? Length.FromInches(7.5), CancellationToken.None);
        return table;
    }
}
