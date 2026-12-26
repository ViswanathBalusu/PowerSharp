// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tables;

/// <summary>What <see cref="TableAutoFit.AutoFitColumns"/> does.</summary>
public sealed record ColumnFitOptions
{
    /// <summary>Gets the fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</summary>
    public IFontProvider? Fonts { get; init; }

    /// <summary>Gets the width of the table, or <see langword="null"/> to keep its width.</summary>
    public Length? TargetWidth { get; init; }

    /// <summary>Gets a value indicating whether the table gets narrower than the target when no paragraph has to wrap.</summary>
    public bool AllowNarrower { get; init; }
}

/// <summary>What <see cref="TableAutoFit.AutoFitColumns"/> did.</summary>
/// <param name="ColumnWidths">The new widths.</param>
/// <param name="OverflowingCells">The cells and merged areas with a word that is wider than the cell, in row-major order.</param>
public sealed record ColumnFitResult(IReadOnlyList<Length> ColumnWidths, IReadOnlyList<TableRange> OverflowingCells);

/// <summary>What <see cref="TableAutoFit.ShrinkTextToFit"/> does.</summary>
public sealed record TextShrinkOptions
{
    /// <summary>Gets the fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</summary>
    public IFontProvider? Fonts { get; init; }

    /// <summary>Gets the smallest size that text gets: 10 points. Text that is smaller already keeps its size.</summary>
    public Length MinimumSize { get; init; } = Length.FromPoints(10);
}

/// <summary>What <see cref="TableAutoFit.ShrinkTextToFit"/> did.</summary>
/// <param name="Scale">The final scale of the sizes: 1 when nothing changed.</param>
/// <param name="Fits">Whether the table is not higher than the target.</param>
/// <param name="Height">The height of the table with the final sizes.</param>
public sealed record TextShrinkResult(Ratio Scale, bool Fits, Length Height);

/// <summary>Fits tables to their content, which PowerPoint does not do (spec 13 section 6.10, FR-TBL-150 to FR-TBL-152). Equal input gives equal results.</summary>
public static class TableAutoFit
{
    /// <summary>
    /// Gives the columns widths that suit their content: wide enough for every paragraph when the table is, else at least for every word. The call is one
    /// change of the presentation.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <param name="cancellationToken">Cancels the measurement; nothing changes then.</param>
    /// <returns>The widths and the cells whose words still do not fit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The target width is not positive or above the largest coordinate.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static ColumnFitResult AutoFitColumns(Table table, ColumnFitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(table);
        options ??= new ColumnFitOptions();
        if (options.TargetWidth is { } width)
        {
            CheckExtent(width, nameof(options));
        }

        long target = options.TargetWidth?.Emu ?? 0;
        if (options.TargetWidth is null)
        {
            foreach (TableColumn column in table.Columns)
            {
                target += column.Width.Emu;
            }
        }

        TableContentWidths content = ContentWidthMeasurer.Measure(table, SharedFonts.For(table.Presentation, options.Fonts), cancellationToken);
        long[] widths = ColumnWidthAllocator.Allocate(content.Columns, target, options.AllowNarrower);
        var overflowing = new List<TableRange>();
        foreach ((TableRange area, ContentWidth needed) in content.Cells)
        {
            long available = 0;
            for (int i = area.Column; i <= area.LastColumn; i++)
            {
                available += widths[i];
            }

            if (needed.Minimum > available + RowHeightSolver.Tolerance)
            {
                overflowing.Add(area);
            }
        }

        Write(table, widths);
        return new ColumnFitResult(Array.ConvertAll(widths, static value => new Length(value)), overflowing);
    }

    /// <summary>
    /// Makes the text of a table smaller by one factor, from 95% down in steps of 5%, until the table is not higher than a target. The sizes are
    /// written to the runs in one change of the presentation.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="targetHeight">The height.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <param name="cancellationToken">Cancels the measurement; nothing changes then.</param>
    /// <returns>The final scale, and whether the table fits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The height is not positive or above the largest coordinate, or the smallest size is not positive.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static TextShrinkResult ShrinkTextToFit(Table table, Length targetHeight, TextShrinkOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(table);
        CheckExtent(targetHeight, nameof(targetHeight));
        options ??= new TextShrinkOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MinimumSize, Length.FromPoints(1), nameof(options));
        return TextShrinker.Shrink(table, targetHeight.Emu, options.MinimumSize, SharedFonts.For(table.Presentation, options.Fonts), cancellationToken);
    }

    private static void Write(Table table, long[] widths)
    {
        using var batch = ChangeBatch.Begin(table);
        long sum = 0;
        for (int i = 0; i < widths.Length; i++)
        {
            table.Columns[i].Width = new Length(Math.Min(widths[i], Length.MaxCoordinate.Emu));
            sum += widths[i];
        }

        if (table.Transform is { Extent: { } extent } transform)
        {
            table.Transform = transform with { Extent = new Size2D(new Length(Math.Min(sum, Length.MaxCoordinate.Emu)), extent.Height) };
        }
    }

    private static void CheckExtent(Length value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, Length.Zero, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Length.MaxCoordinate, name);
    }
}
