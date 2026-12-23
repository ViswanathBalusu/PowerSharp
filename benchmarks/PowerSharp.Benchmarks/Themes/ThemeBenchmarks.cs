// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Benchmarks.Themes;

/// <summary>The theme paths against NFR-THM-001 to 004 (T08.13.01).</summary>
public static class ThemeBenchmarks
{
    /// <summary>Asks for the effective theme of a slide that has been asked before.</summary>
    /// <param name="lookups">The number of lookups of a run; the time is that of one.</param>
    /// <returns>The result.</returns>
    public static BudgetResult CachedLookup(int lookups = 100_000)
    {
        using Presentation deck = SlideEditingBenchmarks.Deck(1);
        Slide slide = deck.Slides[0];
        (double time, long bytes) = BudgetResult.Best(
            5,
            () => slide,
            target =>
            {
                for (int i = 0; i < lookups; i++)
                {
                    _ = target.GetEffectiveTheme();
                }
            },
            dispose: false);
        return new BudgetResult("NFR-THM-001 effective theme, cached", time / lookups, bytes / lookups, 0.001, 0);
    }

    /// <summary>Composes the effective theme again after the theme changed.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Compose(int runs = 50)
    {
        using Presentation deck = SlideEditingBenchmarks.Deck(1);
        int shade = 0;
        (double time, long bytes) = BudgetResult.Best(
            runs,
            () =>
            {
                deck.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(1, 2, (byte)++shade);
                return deck.Slides[0];
            },
            static slide => slide.GetEffectiveTheme(),
            dispose: false);
        return new BudgetResult("NFR-THM-001 effective theme, composed", time, bytes, 0.05, 0);
    }

    /// <summary>Resolves scheme colors with two transforms each.</summary>
    /// <param name="colors">The number of colors; 100000 in the budget.</param>
    /// <returns>The result.</returns>
    public static BudgetResult ResolveColors(int colors = 100_000)
    {
        using Presentation deck = SlideEditingBenchmarks.Deck(1);
        EffectiveTheme theme = deck.Slides[0].GetEffectiveTheme();
        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent1).WithTransforms([ColorTransform.Tint(new Ratio(60_000)), ColorTransform.Shade(new Ratio(80_000))]);
        (double time, long bytes) = BudgetResult.Best(
            5,
            () => theme,
            target =>
            {
                for (int i = 0; i < colors; i++)
                {
                    _ = target.Resolve(spec);
                }
            },
            dispose: false);
        return new BudgetResult("NFR-THM-002 resolve scheme colors", time, bytes, 20, 0);
    }

    /// <summary>Parses a theme of about 40 KB.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Parse(int runs = 20)
    {
        byte[] theme = LargeTheme();
        (double time, long bytes) = BudgetResult.Best(runs, () => new MemoryStream(theme), static stream => Theme.Load(stream));
        return new BudgetResult("NFR-THM-003 parse a theme of " + theme.Length + " bytes", time, bytes, 2, 256 * 1024);
    }

    /// <summary>Applies another theme to a deck of many slides.</summary>
    /// <param name="slides">The number of slides; 500 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Apply(int slides = 500, int runs = 5)
    {
        using var saved = new MemoryStream();
        using (var other = Presentation.Create())
        {
            // Another accent, so that the theme is not the one the deck has.
            other.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(10, 120, 90);
            other.Masters[0].Theme.Save(saved);
        }

        (double time, long bytes) = BudgetResult.Best(
            runs,
            () => (Deck: SlideEditingBenchmarks.Deck(slides), Theme: Theme.Load(new MemoryStream(saved.ToArray()))),
            static input =>
            {
                input.Deck.ApplyTheme(input.Theme);
            });
        return new BudgetResult("NFR-THM-004 apply a theme", time, bytes, 20, 0);
    }

    // The theme of the default template with custom colors added until the XML has about 40 KB.
    private static byte[] LargeTheme()
    {
        const string Ns = "http://schemas.openxmlformats.org/drawingml/2006/main";
        string colors = string.Concat(Enumerable.Range(0, 620).Select(static i => $"<a:custClr name=\"Color {i:000}\"><a:srgbClr val=\"{i:X6}\"/></a:custClr>"));
        return System.Text.Encoding.UTF8.GetBytes($"<a:theme xmlns:a=\"{Ns}\" name=\"Large\"><a:themeElements/><a:custClrLst>{colors}</a:custClrLst></a:theme>");
    }
}
