// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;

namespace PowerSharp.Benchmarks.Tables;

/// <summary>
/// Measures the effective formats of every cell of a 100 x 20 table (NFR-TBL-002) and the layout of the table with short texts (NFR-TBL-003;
/// T13.17.02, TR-TBL-013).
/// </summary>
public static class TableLayoutBenchmarks
{
    /// <summary>The budget of the effective formats in milliseconds (NFR-TBL-002).</summary>
    public const double FormatBudgetMilliseconds = 2.0;

    /// <summary>The budget of the layout in milliseconds (NFR-TBL-003).</summary>
    public const double LayoutBudgetMilliseconds = 15.0;

    /// <summary>Times both. The warm-up loads the fonts, which the layout budget excludes.</summary>
    /// <param name="warmup">The runs that are not measured.</param>
    /// <param name="iterations">The measured runs; the median of them is the result.</param>
    /// <returns>The median times.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static TableLayoutResult Measure(int warmup = 5, int iterations = 25)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        using Presentation presentation = CreateDeck(out Table table);

        // A change of the options before each run empties the region caches, as the first read after an edit finds them.
        double formats = TableMappingBenchmarks.Time(() => ResolveAll(table), () => Touch(table), warmup, iterations);
        double layout = TableMappingBenchmarks.Time(() => TableLayoutEngine.Layout(table), null, warmup, iterations);
        return new TableLayoutResult(formats, layout);
    }

    /// <summary>Makes a deck with a styled 100 x 20 table, every cell of which has a short text.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The deck; the caller disposes of it.</returns>
    internal static Presentation CreateDeck(out Table table)
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        table = presentation.Slides[0].Shapes.Shapes.AddTable(TableMappingBenchmarks.Rows, TableMappingBenchmarks.Columns, BuiltInTableStyle.MediumStyle2Accent1);
        for (int r = 0; r < table.Rows.Count; r++)
        {
            for (int c = 0; c < table.Columns.Count; c++)
            {
                // Every cell has its own text, so that no layout of one serves another.
                table.SetText(r, c, string.Create(CultureInfo.InvariantCulture, $"{r}.{c}"));
            }
        }

        return presentation;
    }

    /// <summary>Changes an option of the table, which empties its region caches.</summary>
    /// <param name="table">The table.</param>
    internal static void Touch(Table table)
    {
        table.Options = table.Options with { LastColumn = !table.Options.LastColumn };
    }

    /// <summary>Reads the effective format of every cell.</summary>
    /// <param name="table">The table.</param>
    internal static void ResolveAll(Table table)
    {
        for (int r = 0; r < table.Rows.Count; r++)
        {
            for (int c = 0; c < table.Columns.Count; c++)
            {
                _ = table.GetEffectiveCellFormat(r, c);
            }
        }
    }
}

/// <summary>The result of <see cref="TableLayoutBenchmarks.Measure"/>, in milliseconds.</summary>
/// <param name="Formats">The effective formats of all cells.</param>
/// <param name="Layout">The layout of the table.</param>
public readonly record struct TableLayoutResult(double Formats, double Layout)
{
    /// <summary>Gets each time with its budget.</summary>
    public IReadOnlyList<BudgetResult> Budgets =>
    [
        new("NFR-TBL-002 effective formats of a 100 x 20 table", Formats, 0, TableLayoutBenchmarks.FormatBudgetMilliseconds, 0),
        new("NFR-TBL-003 layout of a 100 x 20 table", Layout, 0, TableLayoutBenchmarks.LayoutBudgetMilliseconds, 0),
    ];

    /// <summary>Gets a value indicating whether the budgets of NFR-TBL-002 and NFR-TBL-003 hold.</summary>
    public bool WithinBudget => Budgets.All(static result => result.WithinBudget);
}
