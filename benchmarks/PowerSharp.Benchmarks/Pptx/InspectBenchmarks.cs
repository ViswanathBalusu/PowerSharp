// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Benchmarks.Pptx;

/// <summary>
/// Measures <see cref="Presentation.Inspect(string, InspectOptions?)"/> on a small and on a 1 GB package against the budget of NFR-PPTX-004 (T21.19.04): under 15 ms for
/// an unencrypted package of any size, after warm-up on the reference machine of chapter 35.
/// </summary>
/// <remarks>
/// <para>
/// The small package is the 100-slide text-heavy deck of the other PPTX benchmarks (<see cref="PptxBenchmarkSupport.CreateTextHeavyDeck"/>). The large one is the minimal
/// presentation with stored media parts, written to a temporary file entry by entry, so the generator never holds a media part in memory; the file is deleted when the
/// measurement ends. Both are inspected from a file, as a server that triages uploads does, so the time includes opening it. The system caches the file, so the disk is
/// not measured.
/// </para>
/// </remarks>
public static class InspectBenchmarks
{
    /// <summary>The time budget of one inspection in milliseconds (NFR-PPTX-004).</summary>
    public const double BudgetMilliseconds = 15.0;

    /// <summary>The media of the large package in bytes: 1 GB.</summary>
    public const long LargeMediaBytes = 1024L * 1024 * 1024;

    private const int MediaPartCount = 8;

    private const int ChunkBytes = 1024 * 1024;

    private const string VideoRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/video";

    /// <summary>Times and counts the allocations of inspecting the small and the large package. The defaults are the short form, which runs in under a minute.</summary>
    /// <param name="warmup">The inspections of each package that are not measured.</param>
    /// <param name="iterations">The measured inspections of each package; the median of them is the result.</param>
    /// <param name="largeMediaBytes">The media of the large package in bytes.</param>
    /// <returns>The median time and allocation of one inspection of each package.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative, <paramref name="iterations"/> is below 1 or <paramref name="largeMediaBytes"/> is below 0.</exception>
    public static InspectResult Measure(int warmup = 3, int iterations = 15, long largeMediaBytes = LargeMediaBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(largeMediaBytes);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-inspect-");
        try
        {
            string small = Path.Combine(directory.FullName, "small.pptx");
            string large = Path.Combine(directory.FullName, "large.pptx");
            File.WriteAllBytes(small, PptxBenchmarkSupport.CreateTextHeavyDeck());
            WriteMediaDeck(large, largeMediaBytes);
            (double smallMilliseconds, long smallAllocated) = PptxBenchmarkSupport.Time(_ => Inspect(small, PptxBenchmarkSupport.SlideCount), warmup, iterations);
            (double largeMilliseconds, long largeAllocated) = PptxBenchmarkSupport.Time(_ => Inspect(large, 1), warmup, iterations);
            return new InspectResult(
                new FileInfo(small).Length,
                smallMilliseconds,
                smallAllocated,
                new FileInfo(large).Length,
                largeMilliseconds,
                largeAllocated);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Inspects the package at <paramref name="path"/> once.</summary>
    /// <param name="path">The path of the package.</param>
    /// <param name="slideCount">The number of slides that the package has.</param>
    /// <exception cref="InvalidOperationException">The inspection reports another number of slides.</exception>
    public static void Inspect(string path, int slideCount)
    {
        PresentationInfo info = Presentation.Inspect(path);
        if (info.SlideCount != slideCount)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Inspect found {info.SlideCount} slides, expected {slideCount}."));
        }
    }

    // The minimal presentation with media parts that its slide leads to, stored, as PowerPoint stores video.
    private static void WriteMediaDeck(string path, long mediaBytes)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = builder.Parts[0];
        foreach (OpcPart part in builder.Parts)
        {
            if (string.Equals(part.PartName, MinimalPptx.SlidePartName, StringComparison.Ordinal))
            {
                slide = part;
            }
        }

        for (int i = 1; i <= MediaPartCount; i++)
        {
            builder.AddPart(string.Create(CultureInfo.InvariantCulture, $"/ppt/media/media{i}.mp4"), "video/mp4", [0]);
            slide.AddRelationship(VideoRelationshipType, string.Create(CultureInfo.InvariantCulture, $"../media/media{i}.mp4"), id: string.Create(CultureInfo.InvariantCulture, $"rId{10 + i}"));
        }

        using var input = new ZipArchive(new MemoryStream(builder.Build()), ZipArchiveMode.Read);
        using var output = new ZipArchive(new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None), ZipArchiveMode.Create);
        foreach (ZipArchiveEntry entry in input.Entries)
        {
            if (entry.FullName.StartsWith("ppt/media/", StringComparison.Ordinal))
            {
                continue;
            }

            using Stream source = entry.Open();
            using Stream target = output.CreateEntry(entry.FullName, CompressionLevel.Optimal).Open();
            source.CopyTo(target);
        }

        byte[] chunk = new byte[ChunkBytes];
        for (int i = 1; i <= MediaPartCount; i++)
        {
            using Stream target = output.CreateEntry(string.Create(CultureInfo.InvariantCulture, $"ppt/media/media{i}.mp4"), CompressionLevel.NoCompression).Open();
            for (long left = mediaBytes / MediaPartCount; left > 0; left -= chunk.Length)
            {
                target.Write(chunk, 0, (int)Math.Min(left, chunk.Length));
            }
        }
    }
}

/// <summary>The result of <see cref="InspectBenchmarks.Measure"/>.</summary>
/// <param name="SmallBytes">The size of the small package in bytes.</param>
/// <param name="SmallMilliseconds">The median time of one inspection of the small package.</param>
/// <param name="SmallAllocatedBytes">The median number of bytes allocated by one inspection of the small package, on all threads.</param>
/// <param name="LargeBytes">The size of the large package in bytes.</param>
/// <param name="LargeMilliseconds">The median time of one inspection of the large package.</param>
/// <param name="LargeAllocatedBytes">The median number of bytes allocated by one inspection of the large package, on all threads.</param>
public readonly record struct InspectResult(
    long SmallBytes,
    double SmallMilliseconds,
    long SmallAllocatedBytes,
    long LargeBytes,
    double LargeMilliseconds,
    long LargeAllocatedBytes)
{
    /// <summary>Gets a value indicating whether both times are within <see cref="InspectBenchmarks.BudgetMilliseconds"/>.</summary>
    public bool WithinBudget => SmallMilliseconds < InspectBenchmarks.BudgetMilliseconds && LargeMilliseconds < InspectBenchmarks.BudgetMilliseconds;
}
