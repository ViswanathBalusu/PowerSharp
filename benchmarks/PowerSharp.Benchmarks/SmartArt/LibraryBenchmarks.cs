// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.SmartArt;

/// <summary>Times the first use of the definitions of the library and counts what they hold (T18.29.03, NFR-SMA-005): under 1 ms each, and under 8 MB together.</summary>
public static class LibraryBenchmarks
{
    /// <summary>The time budget of one definition in milliseconds.</summary>
    public const double BudgetMilliseconds = 1;

    /// <summary>The memory budget of all definitions together.</summary>
    public const long BudgetBytes = 8 * 1024 * 1024;

    /// <summary>Creates a deck whose only diagram, of one node, has the largest layout definition of the library.</summary>
    /// <returns>The package.</returns>
    public static byte[] CreateDeck()
    {
        (Presentation presentation, _) = SmartArtBenchmarkDeck.Create(SmartArtLayout.OrganizationChart, 1);
        using Presentation owned = presentation;
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    /// <summary>Reads every definition of a library.</summary>
    /// <param name="library">The library.</param>
    /// <param name="report">Receives the name and the time of each definition in milliseconds, or <see langword="null"/>.</param>
    /// <returns>The definitions.</returns>
    public static IReadOnlyList<object> ReadAll(SmartArtLibrary library, Action<string, double>? report = null)
    {
        ArgumentNullException.ThrowIfNull(library);
        var definitions = new List<object>();
        foreach (SmartArtLayout layout in Enum.GetValues<SmartArtLayout>())
        {
            Read(layout.ToString(), () => library.TryGetLayout(layout, out LayoutDefinition? definition) ? definition : null);
        }

        foreach (SmartArtColorStyle style in Enum.GetValues<SmartArtColorStyle>())
        {
            Read(style.ToString(), () => library.TryGetColors(style, out ColorsDefinition? definition) ? definition : null);
        }

        foreach (SmartArtQuickStyle style in Enum.GetValues<SmartArtQuickStyle>())
        {
            Read(style.ToString(), () => library.TryGetQuickStyle(style, out QuickStyleDefinition? definition) ? definition : null);
        }

        return definitions;

        void Read(string name, Func<object?> read)
        {
            long start = Stopwatch.GetTimestamp();
            object? definition = read();
            double time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (definition is not null)
            {
                definitions.Add(definition);
                report?.Invoke(name, time);
            }
        }
    }

    /// <summary>Measures the slowest definition and the memory of all.</summary>
    /// <param name="create">Creates a library of which nothing has been read.</param>
    /// <param name="runs">The number of counted runs; the best time of each definition counts.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Measure(Func<SmartArtLibrary> create, int runs = 20)
    {
        ArgumentNullException.ThrowIfNull(create);
        var best = new Dictionary<string, double>(StringComparer.Ordinal);
        for (int run = 0; run <= runs; run++)
        {
            _ = ReadAll(create(), (name, time) => best[name] = run == 0 ? double.MaxValue : Math.Min(best[name], time));
        }

        (string slowest, double longest) = (string.Empty, 0);
        foreach ((string name, double time) in best)
        {
            (slowest, longest) = time > longest ? (name, time) : (slowest, longest);
        }

        long before = RetainedMemory.Read();
        SmartArtLibrary library = create();
        IReadOnlyList<object> definitions = ReadAll(library);
        long held = RetainedMemory.Read() - before;
        GC.KeepAlive(library);
        GC.KeepAlive(definitions);
        return new BudgetResult("NFR-SMA-005 " + definitions.Count + " definitions, the slowest is " + slowest, longest, held, BudgetMilliseconds, BudgetBytes);
    }
}
