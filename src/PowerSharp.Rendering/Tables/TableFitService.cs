// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tables;

/// <summary>Writes the sizes of laid out tables at save and measures cells (FR-TBL-008, FR-TBL-133). It keeps no state between calls.</summary>
internal sealed class TableFitService : ITableFitService, ITableAutoFitter
{
    private readonly IFontProvider? _fonts;

    /// <summary>Creates the service.</summary>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those of <see cref="SharedFonts"/>, which are looked for at the first use.</param>
    internal TableFitService(IFontProvider? fonts = null)
    {
        _fonts = fonts;
    }

    private IFontProvider Fonts => _fonts ?? SharedFonts.Provider;

    /// <inheritdoc/>
    public TableFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        int examined = 0;
        int updated = 0;
        DerivedUpdate? update = null;
        try
        {
            foreach (Table table in TextFitService.EnumeratePages(presentation).SelectMany(static page => page.Shapes.Descendants()).OfType<Table>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (table.Columns.Count == 0 || table.Rows.Count == 0 || (scope == AutofitRecompute.Dirty && !table.IsLayoutDirty))
                {
                    continue;
                }

                examined++;
                TableLayout layout = TableLayoutEngine.Build(table, CellTextMeasurer.Create(SharedFonts.For(presentation, Fonts), cancellationToken: cancellationToken), cancellationToken).Layout;
                DeclaredTransform? frame = GetFrame(table, layout.Size);
                if (frame is not null || HasOtherSizes(table, layout))
                {
                    update ??= DerivedUpdate.Begin(presentation);
                    Write(table, layout, frame);
                    updated++;
                }

                table.MarkLayoutClean();
            }
        }
        finally
        {
            update?.Dispose();
        }

        return new TableFitReport(examined, updated);
    }

    /// <inheritdoc/>
    public TableCellBounds Measure(TableCell cell, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (cell.Row?.Parent is not Table table)
        {
            throw new ArgumentException(cell.DiagnosticName + " is not in a table.", nameof(cell));
        }

        TableLayout layout = TableLayoutEngine.Build(table, CellTextMeasurer.Create(SharedFonts.For(cell.Presentation, Fonts), cancellationToken: cancellationToken), cancellationToken).Layout;
        CellLayout place = layout.GetCell(cell.RowIndex, cell.ColumnIndex);
        return new TableCellBounds(place.Bounds.X, place.Bounds.Y, place.Bounds.Width, place.Bounds.Height, place.MinimalHeight);
    }

    /// <inheritdoc/>
    IReadOnlyList<TableRange> ITableAutoFitter.FitColumns(Table table, Length? targetWidth, CancellationToken cancellationToken)
    {
        return TableAutoFit.AutoFitColumns(table, new ColumnFitOptions { Fonts = Fonts, TargetWidth = targetWidth }, cancellationToken).OverflowingCells;
    }

    /// <inheritdoc/>
    bool ITableAutoFitter.ShrinkText(Table table, Length targetHeight, Length minimumSize, CancellationToken cancellationToken)
    {
        var options = new TextShrinkOptions { Fonts = Fonts, MinimumSize = minimumSize };
        return TableAutoFit.ShrinkTextToFit(table, targetHeight, options, cancellationToken).Fits;
    }
    private static bool HasOtherSizes(Table table, TableLayout layout)
    {
        return table.Rows.Select(static row => row.Height).Zip(layout.EffectiveRowHeights).Any(static pair => pair.First != pair.Second)
            || table.Columns.Select(static column => column.Width).Zip(layout.ColumnWidths).Any(static pair => pair.First != pair.Second);
    }

    // The frame with the size of the table, or null when it has it. A frame without a transform keeps none: the writer gives it the size of the grid.
    private static DeclaredTransform? GetFrame(Table table, Size2D size)
    {
        return table.Transform is { Extent: { } extent } transform && (IsOther(extent.Width, size.Width) || IsOther(extent.Height, size.Height))
            ? transform with { Extent = new Size2D(Length.Min(size.Width, Length.MaxCoordinate), Length.Min(size.Height, Length.MaxCoordinate)) }
            : null;
    }

    private static bool IsOther(Length a, Length b)
    {
        return Math.Abs(a.Emu - b.Emu) > RowHeightSolver.Tolerance;
    }

    private static void Write(Table table, TableLayout layout, DeclaredTransform? frame)
    {
        for (int i = 0; i < table.Rows.Count; i++)
        {
            table.Rows[i].Height = Length.Min(layout.EffectiveRowHeights[i], Length.MaxCoordinate);
        }

        for (int i = 0; i < table.Columns.Count; i++)
        {
            table.Columns[i].Width = Length.Min(layout.ColumnWidths[i], Length.MaxCoordinate);
        }

        if (frame is not null)
        {
            table.Transform = frame;
        }
    }
}
