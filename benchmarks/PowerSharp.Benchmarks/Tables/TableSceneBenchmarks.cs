// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Rendering;
using PowerSharp.Tables;

namespace PowerSharp.Benchmarks.Tables;

/// <summary>
/// Measures the scene of a 20 x 10 table (NFR-TBL-005; T13.17.03, TR-TBL-013): the display list of a slide with the table less that of the same slide
/// without it. The cells are empty, because the budget excludes text shaping.
/// </summary>
public static class TableSceneBenchmarks
{
    /// <summary>The budget in milliseconds (NFR-TBL-005).</summary>
    public const double BudgetMilliseconds = 3.0;

    /// <summary>Times the scene construction.</summary>
    /// <param name="warmup">The runs that are not measured.</param>
    /// <param name="iterations">The measured runs; the median of them is the result.</param>
    /// <returns>The median time that the table adds, with its budget.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static BudgetResult Measure(int warmup = 5, int iterations = 25)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        using Presentation empty = CreateDeck(table: false);
        using Presentation presentation = CreateDeck(table: true);
        double without = TableMappingBenchmarks.Time(() => empty.Slides[0].BuildDisplayList(), null, warmup, iterations);
        double with = TableMappingBenchmarks.Time(() => presentation.Slides[0].BuildDisplayList(), null, warmup, iterations);
        return new BudgetResult("NFR-TBL-005 scene of a 20 x 10 table", Math.Max(0, with - without), 0, BudgetMilliseconds, 0);
    }

    /// <summary>Makes a deck with one slide, with or without the table.</summary>
    /// <param name="table">Whether the slide has the table.</param>
    /// <returns>The deck; the caller disposes of it.</returns>
    internal static Presentation CreateDeck(bool table)
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        if (table)
        {
            _ = presentation.Slides[0].Shapes.Shapes.AddTable(20, 10, BuiltInTableStyle.MediumStyle2Accent1);
        }

        return presentation;
    }
}
