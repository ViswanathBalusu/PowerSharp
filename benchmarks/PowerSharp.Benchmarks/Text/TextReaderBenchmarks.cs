// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;

namespace PowerSharp.Benchmarks.Text;

/// <summary>
/// Measures (T11.26.03) how fast DrawingML text markup is read (NFR-TXT-005: at least 50 MB/s): the uncompressed bytes of the slide parts of the 50-slide deck
/// divided by the time of loading it and reaching every run. Loading includes the other parts, so the number is a lower bound of the reader alone.
/// </summary>
public static class TextReaderBenchmarks
{
    /// <summary>The throughput budget in megabytes (10^6 bytes) per second (NFR-TXT-005).</summary>
    public const double BudgetMegabytesPerSecond = 50;

    /// <summary>Loads the deck several times; the median of the iterations is the result.</summary>
    /// <param name="iterations">The measured loads.</param>
    /// <returns>The size and the throughput.</returns>
    public static TextReaderResult Measure(int iterations = 9)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        (byte[] package, long bytes) = CreatePackage();
        double[] times = new double[iterations];
        for (int i = -2; i < iterations; i++)
        {
            var clock = Stopwatch.StartNew();
            Read(package);
            clock.Stop();
            if (i >= 0)
            {
                times[i] = clock.Elapsed.TotalSeconds;
            }
        }

        Array.Sort(times);
        return new TextReaderResult(bytes, bytes / times[iterations / 2] / 1_000_000);
    }

    /// <summary>Saves the 50-slide deck.</summary>
    /// <returns>The file, and the uncompressed bytes of its slide parts.</returns>
    public static (byte[] Package, long SlideBytes) CreatePackage()
    {
        using var output = new MemoryStream();
        using (Presentation deck = EffectiveTextBenchmarks.CreateDeck())
        {
            deck.Save(output, DocumentFormat.Pptx);
        }

        byte[] package = output.ToArray();
        long bytes = 0;
        using (var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal))
                {
                    bytes += entry.Length;
                }
            }
        }

        return (package, bytes);
    }

    /// <summary>Loads the deck of <see cref="CreatePackage"/> and reaches every run.</summary>
    /// <param name="package">The file.</param>
    public static void Read(byte[] package)
    {
        using var loaded = Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx });
        if (loaded.FindText("no such text").Count != 0)
        {
            throw new InvalidOperationException("The deck holds text that it should not.");
        }
    }
}

/// <summary>The result of <see cref="TextReaderBenchmarks.Measure"/>.</summary>
/// <param name="SlideBytes">The uncompressed bytes of the slide parts.</param>
/// <param name="MegabytesPerSecond">The throughput.</param>
public readonly record struct TextReaderResult(long SlideBytes, double MegabytesPerSecond)
{
    /// <summary>Gets a value indicating whether the throughput reaches the budget.</summary>
    public bool WithinBudget => MegabytesPerSecond >= TextReaderBenchmarks.BudgetMegabytesPerSecond;
}
