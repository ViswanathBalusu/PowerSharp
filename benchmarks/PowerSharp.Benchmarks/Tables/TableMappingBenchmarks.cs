// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives;
using PowerSharp.Tables;

namespace PowerSharp.Benchmarks.Tables;

/// <summary>
/// Measures reading and writing a 100 x 20 table (NFR-TBL-001) and merge, split, insert and delete on it (NFR-TBL-004; T13.17.01, TR-TBL-013).
/// </summary>
/// <remarks>
/// Reading and writing are the difference between a deck with the table and the same deck without it. The cells hold no text, because the budget
/// excludes text bodies.
/// </remarks>
public static class TableMappingBenchmarks
{
    /// <summary>The rows of the table.</summary>
    public const int Rows = 100;

    /// <summary>The columns of the table.</summary>
    public const int Columns = 20;

    /// <summary>The budget of a read and of a write in milliseconds (NFR-TBL-001).</summary>
    public const double MappingBudgetMilliseconds = 3.0;

    /// <summary>The budget of each structural edit in milliseconds (NFR-TBL-004).</summary>
    public const double EditBudgetMilliseconds = 1.0;

    /// <summary>Times the read, the write and the edits.</summary>
    /// <param name="warmup">The runs that are not measured.</param>
    /// <param name="iterations">The measured runs; the median of them is the result.</param>
    /// <returns>The median times.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static TableMappingResult Measure(int warmup = 5, int iterations = 25)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        byte[] with = CreateDeck(table: true);
        byte[] without = CreateDeck(table: false);
        double read = Math.Max(0, Read(with, warmup, iterations) - Read(without, warmup, iterations));
        double write = Math.Max(0, Write(with, warmup, iterations) - Write(without, warmup, iterations));

        using var presentation = Presentation.Load(with);
        var table = (Table)presentation.Slides[0].Shapes.Shapes[^1];
        double insert = Time(() => table.InsertRows(50, 1), () => table.DeleteRows(50, 1), warmup, iterations);
        double delete = Time(() => table.DeleteRows(50, 1), () => table.InsertRows(50, 1), warmup, iterations);
        double merge = Time(() => table.MergeCells(new TableRange(10, 10, 2, 2)), () => table.UnmergeCells(10, 10), warmup, iterations);
        // A split halves the column; the width is put back, or repeated runs would leave nothing to split.
        Length width = table.Columns[10].Width;
        double split = Time(
            () => table.SplitCell(20, 10, 2, 1),
            () =>
            {
                table.DeleteColumns(11, 1);
                table.Columns[10].Width = width;
            },
            warmup,
            iterations);
        return new TableMappingResult(read, write, insert, delete, merge, split);
    }

    /// <summary>Makes a deck with one slide, with or without the table. The cells of the table have no text bodies, as the budget of the mapping excludes them (NFR-TBL-001).</summary>
    /// <param name="table">Whether the slide has the table.</param>
    /// <returns>The bytes of the package.</returns>
    internal static byte[] CreateDeck(bool table)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        if (table)
        {
            _ = presentation.Slides[0].Shapes.Shapes.AddTable(Rows, Columns);
        }

        var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry part in package.Entries.Where(static part => part.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal)).ToList())
            {
                RemoveBodies(part);
            }
        }

        return stream.ToArray();
    }

    // A cell may have no body in a file; it is read as it is and written with the empty one that the schema asks for.
    private static void RemoveBodies(ZipArchiveEntry part)
    {
        const string Start = "<a:txBody>";
        const string End = "</a:txBody>";
        string text;
        using (var reader = new StreamReader(part.Open()))
        {
            text = reader.ReadToEnd();
        }

        var kept = new StringBuilder(text.Length);
        int from = 0;
        for (int start; (start = text.IndexOf(Start, from, StringComparison.Ordinal)) >= 0;)
        {
            _ = kept.Append(text, from, start - from);
            from = text.IndexOf(End, start, StringComparison.Ordinal) + End.Length;
        }

        _ = kept.Append(text, from, text.Length - from);
        using var writer = new StreamWriter(part.Open());
        writer.BaseStream.SetLength(0);
        writer.Write(kept);
    }

    /// <summary>Loads a deck and its slide.</summary>
    /// <param name="deck">The bytes of the package.</param>
    internal static void Load(byte[] deck)
    {
        using var presentation = Presentation.Load(deck);
        _ = presentation.Slides[0].Shapes.Shapes.Count;
    }

    private static double Read(byte[] deck, int warmup, int iterations)
    {
        return Time(() => Load(deck), null, warmup, iterations);
    }

    private static double Write(byte[] deck, int warmup, int iterations)
    {
        using var presentation = Presentation.Load(deck);
        var target = new MemoryStream();
        int edit = 0;
        return Time(
            () =>
            {
                target.SetLength(0);
                presentation.Save(target, DocumentFormat.Pptx);
            },

            // A new name marks the slide as changed, so that the next save writes its part again.
            () => presentation.Slides[0].Name = (++edit % 2) == 0 ? "a" : "b",
            warmup,
            iterations);
    }

    // The median of the timed action; the other one puts the state back and is not timed. It also runs before the first timed run.
    internal static double Time(Action action, Action? restore, int warmup, int iterations)
    {
        double[] times = new double[iterations];
        for (int i = -warmup; i < iterations; i++)
        {
            long start = Stopwatch.GetTimestamp();
            action();
            double milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            restore?.Invoke();
            if (i >= 0)
            {
                times[i] = milliseconds;
            }
        }

        Array.Sort(times);
        return times[iterations / 2];
    }
}

/// <summary>The result of <see cref="TableMappingBenchmarks.Measure"/>, in milliseconds.</summary>
/// <param name="Read">The time that the table adds to loading the deck.</param>
/// <param name="Write">The time that the table adds to saving the deck.</param>
/// <param name="Insert">Inserting one row.</param>
/// <param name="Delete">Deleting one row.</param>
/// <param name="Merge">Merging four cells.</param>
/// <param name="Split">Splitting one cell into two.</param>
public readonly record struct TableMappingResult(double Read, double Write, double Insert, double Delete, double Merge, double Split)
{
    /// <summary>Gets each time with its budget.</summary>
    public IReadOnlyList<BudgetResult> Budgets =>
    [
        new("NFR-TBL-001 reading a 100 x 20 table", Read, 0, TableMappingBenchmarks.MappingBudgetMilliseconds, 0),
        new("NFR-TBL-001 writing a 100 x 20 table", Write, 0, TableMappingBenchmarks.MappingBudgetMilliseconds, 0),
        new("NFR-TBL-004 inserting a row", Insert, 0, TableMappingBenchmarks.EditBudgetMilliseconds, 0),
        new("NFR-TBL-004 deleting a row", Delete, 0, TableMappingBenchmarks.EditBudgetMilliseconds, 0),
        new("NFR-TBL-004 merging four cells", Merge, 0, TableMappingBenchmarks.EditBudgetMilliseconds, 0),
        new("NFR-TBL-004 splitting a cell", Split, 0, TableMappingBenchmarks.EditBudgetMilliseconds, 0),
    ];

    /// <summary>Gets a value indicating whether the budgets of NFR-TBL-001 and NFR-TBL-004 hold.</summary>
    public bool WithinBudget => Budgets.All(static result => result.WithinBudget);
}
