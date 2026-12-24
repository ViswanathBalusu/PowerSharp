// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Benchmarks.Text;

/// <summary>
/// Times discovery of 500 font files, a warm family lookup (NFR-LYT-006), subsetting and the decoding of WOFF2 and MicroType Express (NFR-LYT-008;
/// T12.24.04, TR-LYT-013). The sizes of the generated Unicode tables (NFR-LYT-011) are constants of the generated code, which the test of the
/// benchmarks reports.
/// </summary>
public static class FontPipelineBenchmarks
{
    /// <summary>The budget of cold discovery without a persistent index, in milliseconds (NFR-LYT-006).</summary>
    public const double ColdBudgetMilliseconds = 400.0;

    /// <summary>The budget of cold discovery with the persistent index, in milliseconds (NFR-LYT-006).</summary>
    public const double IndexedBudgetMilliseconds = 50.0;

    /// <summary>The budget of a warm family lookup, in microseconds (NFR-LYT-006).</summary>
    public const double LookupBudgetMicroseconds = 1.0;

    /// <summary>The budget of subsetting 300 glyphs, in milliseconds (NFR-LYT-008).</summary>
    public const double SubsetBudgetMilliseconds = 40.0;

    /// <summary>The budget of decoding 1 MB of WOFF2, in milliseconds (NFR-LYT-008).</summary>
    public const double Woff2BudgetMilliseconds = 20.0;

    /// <summary>The budget of decoding 1 MB of MicroType Express, in milliseconds (NFR-LYT-008).</summary>
    public const double MtxBudgetMilliseconds = 30.0;

    private const int FirstHan = 0x4E00;

    /// <summary>Times discovery over a folder of copies of one font, without and with the persistent index, and a warm lookup.</summary>
    /// <param name="font">The font file that is copied.</param>
    /// <param name="family">Its family.</param>
    /// <param name="files">The number of files.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The cold, indexed and lookup results; the lookup time is that of one lookup.</returns>
    /// <exception cref="InvalidOperationException">The family is not found.</exception>
    public static IReadOnlyList<BudgetResult> Discovery(ReadOnlyMemory<byte> font, string family, int files = 500, int runs = 3)
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory("powersharp-bench-");
        try
        {
            string fonts = root.CreateSubdirectory("fonts").FullName;
            string index = root.CreateSubdirectory("index").FullName;
            for (int i = 0; i < files; i++)
            {
                File.WriteAllBytes(Path.Combine(fonts, string.Create(CultureInfo.InvariantCulture, $"font{i:D3}.ttf")), font.Span);
            }

            var cold = new FontOptions { Sources = new FontSources { Folders = [fonts], IncludeSystemFonts = false } };
            FontOptions indexed = cold with { Sources = cold.Sources with { IndexCacheDirectory = index } };
            Find(indexed, family);
            double coldTime = BudgetResult.Best(runs, () => cold, options => Find(options, family)).Milliseconds;
            double indexedTime = BudgetResult.Best(runs, () => indexed, options => Find(options, family)).Milliseconds;

            // The lookup is in a provider with the one font, because the copies would give its family 500 faces.
            var one = new FontOptions { Sources = new FontSources { MemoryFonts = [font], IncludeSystemFonts = false } };
            using var provider = FontProvider.Create(one);
            var request = new FontRequest(family);
            const int Lookups = 10_000;
            _ = provider.Resolve(request);
            double lookup = BudgetResult.Best(
                runs,
                static () => 0,
                unused =>
                {
                    for (int i = 0; i < Lookups; i++)
                    {
                        _ = provider.Resolve(request);
                    }
                }).Milliseconds / Lookups;
            return
            [
                new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-LYT-006 cold discovery of {files} files"), coldTime, 0, ColdBudgetMilliseconds, 0),
                new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-LYT-006 discovery of {files} files with the index"), indexedTime, 0, IndexedBudgetMilliseconds, 0),
                new BudgetResult("NFR-LYT-006 warm family lookup", lookup, 0, LookupBudgetMicroseconds / 1000, 0),
            ];
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Takes a subset of the Han characters of a large font.</summary>
    /// <param name="face">A face that has the characters from U+4E00.</param>
    /// <param name="glyphs">The number of characters.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes.</returns>
    public static BudgetResult Subset(FontFace face, int glyphs = 300, int runs = 5)
    {
        (double milliseconds, long bytes) = BudgetResult.Best(runs, static () => 0, unused => SubsetOf(face, glyphs));
        return new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-LYT-008 subset of {glyphs} glyphs"), milliseconds, bytes, SubsetBudgetMilliseconds, 0);
    }

    /// <summary>Takes the program of a subset of the Han characters of a large font, as input of the decoders.</summary>
    /// <param name="face">A face that has the characters from U+4E00.</param>
    /// <param name="glyphs">The number of characters.</param>
    /// <returns>The font program.</returns>
    public static byte[] SubsetProgram(FontFace face, int glyphs)
    {
        return SubsetOf(face, glyphs).FontProgram.ToArray();
    }

    /// <summary>Times the decoding of a WOFF2 file.</summary>
    /// <param name="woff2">The file.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes, against the budget of a file of 1 MB, scaled to the size of this one.</returns>
    public static BudgetResult DecodeWoff2(byte[] woff2, int runs = 5)
    {
        ArgumentNullException.ThrowIfNull(woff2);
        return Decode("WOFF2", woff2.Length, () => Woff2Codec.Decode(woff2), Woff2BudgetMilliseconds, runs);
    }

    /// <summary>Times the decoding of MicroType Express data.</summary>
    /// <param name="mtx">The data.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes, against the budget of 1 MB of data, scaled to the size of this one.</returns>
    public static BudgetResult DecodeMtx(byte[] mtx, int runs = 5)
    {
        ArgumentNullException.ThrowIfNull(mtx);
        return Decode("MicroType Express", mtx.Length, () => MtxDecoder.Decode(mtx), MtxBudgetMilliseconds, runs);
    }

    private static BudgetResult Decode(string format, int length, Func<byte[]> decode, double budgetPerMegabyte, int runs)
    {
        int decoded = 0;
        (double milliseconds, long bytes) = BudgetResult.Best(runs, static () => 0, unused => decoded = decode().Length);
        return new BudgetResult(
            string.Create(CultureInfo.InvariantCulture, $"NFR-LYT-008 {format} of {length} bytes to {decoded} bytes"),
            milliseconds,
            bytes,
            budgetPerMegabyte * length / (1024 * 1024),
            0);
    }

    private static FontSubset SubsetOf(FontFace face, int glyphs)
    {
        return FontSubsetter.Subset(face, new SubsetRequest(new HashSet<int>(Enumerable.Range(FirstHan, glyphs))));
    }

    private static void Find(FontOptions options, string family)
    {
        using var provider = FontProvider.Create(options);
        if (!provider.Resolve(new FontRequest(family)).IsResolved)
        {
            throw new InvalidOperationException("The family of the benchmark is not found.");
        }
    }
}
