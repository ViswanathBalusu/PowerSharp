// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Benchmarks.Pptx;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Benchmarks.Text;

/// <summary>Measures shaping without caches for Latin, Arabic and Devanagari text against the budgets of NFR-LYT-004 (T12.24.02, TR-LYT-013).</summary>
/// <remarks>
/// Each text is one item, a line of about 80 characters, shaped again and again on one thread by <see cref="TextShaper.Shared"/>, which keeps no results. The fonts are the
/// Noto fonts of the bundled test font set, so the corpus must be fetched. Characters are UTF-16 code units.
/// </remarks>
public static class ShapingBenchmarks
{
    /// <summary>The least throughput for Latin text in characters per second (NFR-LYT-004).</summary>
    public const double LatinBudget = 3_000_000;

    /// <summary>The least throughput for Arabic text in characters per second (NFR-LYT-004).</summary>
    public const double ArabicBudget = 1_000_000;

    /// <summary>The least throughput for Devanagari text in characters per second (NFR-LYT-004).</summary>
    public const double DevanagariBudget = 500_000;

    /// <summary>The Latin text.</summary>
    public const string LatinText = "The offices in Vienna and Tokyo finished their final review five days earlier.";

    /// <summary>The Arabic text.</summary>
    public const string ArabicText = "أنهت المكاتب في فيينا وطوكيو المراجعة النهائية قبل خمسة أيام من الموعد المحدد للعرض";

    /// <summary>The Devanagari text.</summary>
    public const string DevanagariText = "वियना और टोक्यो के कार्यालयों ने अंतिम समीक्षा निर्धारित समय से पाँच दिन पहले पूरी की";

    private const int ShapesPerRun = 100;

    private const float EmSize = 18f;

    /// <summary>Times shaping the three texts. The defaults are the short form, which runs in a few seconds.</summary>
    /// <param name="warmup">The runs of each text that are not measured; a run shapes the text 100 times.</param>
    /// <param name="iterations">The measured runs of each text; the median of them is the result.</param>
    /// <returns>The throughputs.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static ShapingResult Measure(int warmup = 50, int iterations = 50)
    {
        return new ShapingResult(
            MeasureText("Noto Sans", LatinText, UnicodeScript.Latin, TextDirection.LeftToRight, warmup, iterations),
            MeasureText("Noto Sans Arabic", ArabicText, UnicodeScript.Arabic, TextDirection.RightToLeft, warmup, iterations),
            MeasureText("Noto Sans Devanagari", DevanagariText, UnicodeScript.Devanagari, TextDirection.LeftToRight, warmup, iterations));
    }

    /// <summary>Shapes a text once.</summary>
    /// <param name="text">The text.</param>
    /// <param name="request">The face and the settings.</param>
    /// <exception cref="InvalidOperationException">The face lacks a character of the text.</exception>
    public static void Shape(string text, in ShapingRequest request)
    {
        ShapedText shaped = TextShaper.Shared.Shape(text, 0, text.Length, request);
        if (shaped.GlyphCount == 0 || shaped.GlyphIds.Contains((ushort)0))
        {
            throw new InvalidOperationException("The font lacks a character of the benchmark.");
        }
    }

    private static double MeasureText(string family, string text, UnicodeScript script, TextDirection direction, int warmup, int iterations)
    {
        FontFace face = FontBenchmarks.Open(TestFontFiles.Get(family).ReadAllBytes());
        var request = new ShapingRequest(face, EmSize, direction, ScriptTag.FromScript(script), LanguageSystemTag.Default, false);
        double milliseconds = PptxBenchmarkSupport.Time(
            _ =>
            {
                for (int i = 0; i < ShapesPerRun; i++)
                {
                    Shape(text, request);
                }
            },
            warmup,
            iterations).Milliseconds;
        return text.Length * ShapesPerRun / (milliseconds / 1000);
    }
}

/// <summary>The result of <see cref="ShapingBenchmarks.Measure"/>: median throughputs in characters per second.</summary>
/// <param name="Latin">The throughput for Latin text.</param>
/// <param name="Arabic">The throughput for Arabic text.</param>
/// <param name="Devanagari">The throughput for Devanagari text.</param>
public readonly record struct ShapingResult(double Latin, double Arabic, double Devanagari)
{
    /// <summary>Gets a value indicating whether every throughput is at least its budget.</summary>
    public bool WithinBudget => Latin >= ShapingBenchmarks.LatinBudget && Arabic >= ShapingBenchmarks.ArabicBudget && Devanagari >= ShapingBenchmarks.DevanagariBudget;
}
