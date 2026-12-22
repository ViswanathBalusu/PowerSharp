// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Benchmarks.Pptx;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Benchmarks.Text;

/// <summary>Measures opening a font face, looking up characters and reading outlines against the budgets of NFR-LYT-001 to NFR-LYT-003 (T12.24.01, TR-LYT-013).</summary>
/// <remarks>
/// The fonts are those of the bundled test font set, so the corpus must be fetched: Noto Sans is the typical TrueType font and the 16 MB Noto Sans CJK SC the large
/// CJK font with <c>CFF</c> outlines. The font files are in memory, so the disk is not measured. A face that is loaded by itself has no outline cache.
/// </remarks>
public static class FontBenchmarks
{
    /// <summary>The time budget for opening a typical TrueType font in milliseconds (NFR-LYT-001).</summary>
    public const double TrueTypeOpenBudgetMilliseconds = 0.5;

    /// <summary>The time budget for opening a large CJK font in milliseconds (NFR-LYT-001).</summary>
    public const double CjkOpenBudgetMilliseconds = 3.0;

    /// <summary>The time budget for a warm character lookup in nanoseconds (NFR-LYT-002).</summary>
    public const double LookupBudgetNanoseconds = 20.0;

    /// <summary>The time budget for reading the outline of a simple TrueType glyph in microseconds (NFR-LYT-003).</summary>
    public const double TrueTypeOutlineBudgetMicroseconds = 2.0;

    /// <summary>The time budget for reading the outline of a <c>CFF</c> glyph in microseconds (NFR-LYT-003).</summary>
    public const double CffOutlineBudgetMicroseconds = 5.0;

    private const string LatinLetters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private const int FirstHan = 0x4E00;

    private const int HanCount = 512;

    private const int LookupRounds = 200;

    private const int OutlineRounds = 4;

    /// <summary>Times the operations. The defaults are the short form, which runs in a few seconds.</summary>
    /// <param name="warmup">The runs of each operation that are not measured.</param>
    /// <param name="iterations">The measured runs of each operation; the median of them is the result.</param>
    /// <returns>The median times.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static FontResult Measure(int warmup = 100, int iterations = 100)
    {
        byte[] latin = TestFontFiles.Get("Noto Sans").ReadAllBytes();
        byte[] cjk = TestFontFiles.Get("Noto Sans CJK SC").ReadAllBytes();
        double latinOpen = PptxBenchmarkSupport.Time(_ => Open(latin), warmup, iterations).Milliseconds;
        double cjkOpen = PptxBenchmarkSupport.Time(_ => Open(cjk), warmup, iterations).Milliseconds;

        FontFace latinFace = Open(latin);
        FontFace cjkFace = Open(cjk);
        int[] han = new int[HanCount];
        for (int i = 0; i < han.Length; i++)
        {
            han[i] = FirstHan + i;
        }

        int[] letters = Array.ConvertAll(LatinLetters.ToCharArray(), static letter => (int)letter);
        double latinLookup = PptxBenchmarkSupport.Time(_ => LookUp(latinFace, letters, LookupRounds), warmup, iterations).Milliseconds * 1e6 / (letters.Length * LookupRounds);
        double hanLookup = PptxBenchmarkSupport.Time(_ => LookUp(cjkFace, han, LookupRounds), warmup, iterations).Milliseconds * 1e6 / (han.Length * LookupRounds);

        ushort[] latinGlyphs = GetGlyphs(latinFace, letters);
        ushort[] hanGlyphs = GetGlyphs(cjkFace, han);
        double latinOutline = PptxBenchmarkSupport.Time(_ => ReadOutlines(latinFace, latinGlyphs, OutlineRounds), warmup, iterations).Milliseconds * 1e3 / (latinGlyphs.Length * OutlineRounds);
        double hanOutline = PptxBenchmarkSupport.Time(_ => ReadOutlines(cjkFace, hanGlyphs, OutlineRounds), warmup, iterations).Milliseconds * 1e3 / (hanGlyphs.Length * OutlineRounds);
        return new FontResult(latinOpen, cjkOpen, latinLookup, hanLookup, latinOutline, hanOutline);
    }

    /// <summary>Opens the only face of a font file.</summary>
    /// <param name="data">The font file.</param>
    /// <returns>The face.</returns>
    /// <exception cref="InvalidOperationException">The file does not have exactly one face.</exception>
    public static FontFace Open(ReadOnlyMemory<byte> data)
    {
        IReadOnlyList<FontFace> faces = FontFace.Load(data);
        return faces.Count == 1 ? faces[0] : throw new InvalidOperationException("The benchmark needs a font file with one face.");
    }

    /// <summary>Looks up characters.</summary>
    /// <param name="face">The face.</param>
    /// <param name="codePoints">The characters, all of which the face has.</param>
    /// <param name="rounds">How often each character is looked up.</param>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> or <paramref name="codePoints"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The face lacks a character.</exception>
    public static void LookUp(FontFace face, int[] codePoints, int rounds)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(codePoints);
        int found = 0;
        for (int round = 0; round < rounds; round++)
        {
            foreach (int codePoint in codePoints)
            {
                found += face.TryGetGlyph(codePoint, out _) ? 1 : 0;
            }
        }

        Require(found == codePoints.Length * rounds, "The font lacks a character of the benchmark.");
    }

    /// <summary>Reads the outlines of glyphs from the font.</summary>
    /// <param name="face">A face that was loaded by itself, so that it has no outline cache.</param>
    /// <param name="glyphs">The glyphs, all of which have an outline.</param>
    /// <param name="rounds">How often each outline is read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> or <paramref name="glyphs"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A glyph has no outline.</exception>
    public static void ReadOutlines(FontFace face, ushort[] glyphs, int rounds)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(glyphs);
        bool complete = true;
        for (int round = 0; round < rounds; round++)
        {
            foreach (ushort glyph in glyphs)
            {
                complete &= !face.GetOutline(glyph).IsEmpty;
            }
        }

        Require(complete, "A glyph of the benchmark has no outline.");
    }

    private static ushort[] GetGlyphs(FontFace face, int[] codePoints)
    {
        return Array.ConvertAll(codePoints, codePoint => face.TryGetGlyph(codePoint, out ushort glyph) ? glyph : throw new InvalidOperationException("The font lacks a character of the benchmark."));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}

/// <summary>The result of <see cref="FontBenchmarks.Measure"/>: median times.</summary>
/// <param name="TrueTypeOpenMilliseconds">Opening the typical TrueType font.</param>
/// <param name="CjkOpenMilliseconds">Opening the large CJK font.</param>
/// <param name="LatinLookupNanoseconds">Looking up one letter in the typical font.</param>
/// <param name="HanLookupNanoseconds">Looking up one Han character in the CJK font.</param>
/// <param name="TrueTypeOutlineMicroseconds">Reading the outline of one letter from <c>glyf</c>.</param>
/// <param name="CffOutlineMicroseconds">Reading the outline of one Han character from <c>CFF</c>.</param>
public readonly record struct FontResult(
    double TrueTypeOpenMilliseconds,
    double CjkOpenMilliseconds,
    double LatinLookupNanoseconds,
    double HanLookupNanoseconds,
    double TrueTypeOutlineMicroseconds,
    double CffOutlineMicroseconds)
{
    /// <summary>Gets a value indicating whether every time is within its budget.</summary>
    public bool WithinBudget =>
        TrueTypeOpenMilliseconds < FontBenchmarks.TrueTypeOpenBudgetMilliseconds
        && CjkOpenMilliseconds < FontBenchmarks.CjkOpenBudgetMilliseconds
        && LatinLookupNanoseconds < FontBenchmarks.LookupBudgetNanoseconds
        && HanLookupNanoseconds < FontBenchmarks.LookupBudgetNanoseconds
        && TrueTypeOutlineMicroseconds < FontBenchmarks.TrueTypeOutlineBudgetMicroseconds
        && CffOutlineMicroseconds < FontBenchmarks.CffOutlineBudgetMicroseconds;
}
