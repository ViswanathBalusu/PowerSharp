// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Benchmarks.Text;

/// <summary>
/// Times the layout of a typical slide, warm, and its allocation (NFR-LYT-005), and the recompute of normal autofit for a typical placeholder
/// (NFR-LYT-007; T12.24.03, TR-LYT-013).
/// </summary>
public static class LayoutBenchmarks
{
    /// <summary>The time budget of a slide, in milliseconds (NFR-LYT-005).</summary>
    public const double SlideBudgetMilliseconds = 1.0;

    /// <summary>The byte budget of a slide (NFR-LYT-005).</summary>
    public const long SlideBudgetBytes = 64 * 1024;

    /// <summary>The time budget of an autofit recompute, in milliseconds (NFR-LYT-007).</summary>
    public const double AutofitBudgetMilliseconds = 3.0;

    /// <summary>The text bodies of the typical slide.</summary>
    public const int Bodies = 6;

    // 84 characters with spaces, so that six bodies have 500 glyphs.
    private const string Sentence = "Revenue grew in every region this quarter, and the outlook for next year is stable. ";

    /// <summary>Lays out six bodies of text, after a few unmeasured runs that load the faces and fill the caches.</summary>
    /// <param name="fonts">A provider that has the family.</param>
    /// <param name="family">The family of all runs.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes of one slide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fonts"/> or <paramref name="family"/> is <see langword="null"/>.</exception>
    public static BudgetResult Slide(IFontProvider fonts, string family = "Noto Sans", int runs = 25)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(family);
        TextLayoutInput[] bodies = [.. Enumerable.Range(0, Bodies).Select(_ => Body(family, 18, paragraphs: 1, height: 100, LayoutAutofit.None))];
        LayOut(bodies, fonts);
        (double milliseconds, long bytes) = BudgetResult.Best(runs, static () => 0, unused => LayOut(bodies, fonts));
        return new BudgetResult(
            string.Create(CultureInfo.InvariantCulture, $"NFR-LYT-005 warm layout of {Bodies} bodies, {Bodies * Sentence.Length} characters"),
            milliseconds,
            bytes,
            SlideBudgetMilliseconds,
            SlideBudgetBytes);
    }

    /// <summary>Recomputes the normal autofit of a body placeholder whose eight paragraphs do not fit at their size.</summary>
    /// <param name="fonts">A provider that has the family.</param>
    /// <param name="family">The family of all runs.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes of one recompute.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fonts"/> or <paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The text fits at its size, so that nothing was searched.</exception>
    public static BudgetResult Autofit(IFontProvider fonts, string family = "Noto Sans", int runs = 25)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(family);
        TextLayoutInput input = Body(family, 28, paragraphs: 8, height: 360, new LayoutAutofit(LayoutAutofitKind.Normal, IsStale: true));
        if (TextLayoutEngine.Layout(input, fonts).Autofit is not { FontScale: < 1 })
        {
            throw new InvalidOperationException("The text of the benchmark has to overflow, so that autofit searches a scale.");
        }

        (double milliseconds, long bytes) = BudgetResult.Best(runs, static () => 0, unused => TextLayoutEngine.Layout(input, fonts));
        return new BudgetResult("NFR-LYT-007 normal autofit of a placeholder of 8 paragraphs", milliseconds, bytes, AutofitBudgetMilliseconds, 0);
    }

    private static void LayOut(TextLayoutInput[] bodies, IFontProvider fonts)
    {
        foreach (TextLayoutInput body in bodies)
        {
            _ = TextLayoutEngine.Layout(body, fonts);
        }
    }

    private static TextLayoutInput Body(string family, float size, int paragraphs, float height, LayoutAutofit autofit)
    {
        var slot = new FontSlotRequest(family);
        var style = new LayoutRunStyle { Fonts = new FontSlotRequests(slot, slot, slot), SizePt = size, Language = "en-US" };
        var list = new List<LayoutParagraph>(paragraphs);
        for (int i = 0; i < paragraphs; i++)
        {
            list.Add(new LayoutParagraph(new LayoutParagraphStyle(), [new LayoutInline.Text(Sentence, style, 0, Sentence.Length)], style, null, i));
        }

        return new TextLayoutInput { TextRectangle = new SizeF(600, height), Box = new TextBoxSettings { Autofit = autofit }, Paragraphs = list };
    }
}
