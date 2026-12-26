// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// The lint rules about the content of a slide (spec 38 section 7, T38.04.05): <c>PSL3828</c> too much text and <c>PSL3829</c> fonts and colors outside the theme.
/// </summary>
/// <remarks>
/// <para>
/// Both rules read the visible shapes of a slide, in groups too, and the text of table cells; hidden shapes, notes and the date, footer, slide number and header
/// placeholders are left out.
/// </para>
/// <para>
/// <b>Words</b> are maximal runs of characters without white space that hold a letter or a digit; every Han ideograph, kana or Hangul syllable counts as a word of
/// its own. A paragraph end, a line break and math end a word.
/// </para>
/// <para>
/// <b>Off-brand</b> is an effective typeface of a run or field (in the font slot of its characters; symbol fonts are not judged) that is none of the major and minor
/// fonts of the theme of the slide, or a color of text, shape fill or line that is not a scheme color and is farther than <c>maxDeltaE</c> (CIEDE2000) from
/// every theme color. Each shape gets one finding per typeface and per color.
/// </para>
/// </remarks>
internal static class ContentRules
{
    /// <summary>Gets the rules of this file.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new TooMuchTextRule(), new OffBrandRule()]);

    /// <summary>Counts the words of a text in the sense of the remarks of <see cref="ContentRules"/>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of words.</returns>
    internal static int CountWords(string text)
    {
        int words = 0;
        bool counted = false;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || rune.Value is 0x200B or 0x2060 or 0xFEFF)
            {
                counted = false;
            }
            else if (CoreUnicode.GetScript(rune.Value) is UnicodeScript.Han or UnicodeScript.Hiragana or UnicodeScript.Katakana or UnicodeScript.Hangul
                && Rune.IsLetter(rune))
            {
                words++;
                counted = false;
            }
            else if (!counted && Rune.IsLetterOrDigit(rune))
            {
                words++;
                counted = true;
            }
        }

        return words;
    }

    // The visible content shapes of a slide, in paint order.
    internal static IEnumerable<Shape> Shapes(Slide slide)
    {
        var pending = new Stack<Shape>();
        Push(pending, slide.Shapes.Shapes);
        while (pending.Count > 0)
        {
            Shape shape = pending.Pop();
            if (shape.IsHidden
                || shape.Placeholder is { Type: PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.SlideNumber or PlaceholderType.Header })
            {
                continue;
            }

            if (shape is GroupShape group)
            {
                Push(pending, group.Shapes);
            }

            yield return shape;
        }
    }

    private static void Push(Stack<Shape> pending, ShapeCollection shapes)
    {
        var list = new List<Shape>(shapes);
        for (int i = list.Count - 1; i >= 0; i--)
        {
            pending.Push(list[i]);
        }
    }

    internal static IEnumerable<TextBody> Bodies(Shape shape)
    {
        if (shape is ITextBodyOwner { TextBody: { } body })
        {
            yield return body;
        }
        else if (shape is Table table)
        {
            foreach (TableRow row in table.Rows)
            {
                foreach (TableCell cell in row.Cells)
                {
                    if (cell.TextBody is { } cellBody)
                    {
                        yield return cellBody;
                    }
                }
            }
        }
    }

    private sealed class TooMuchTextRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL3828",
            LintRuleTarget.Slide,
            [new LintThreshold("maxWords", 120, 1, 100_000, "The most words a slide holds without a finding.")]);

        public void Check(LintContext context)
        {
            var text = new StringBuilder();
            foreach (Shape shape in Shapes(context.Slide))
            {
                foreach (TextBody body in Bodies(shape))
                {
                    foreach (Paragraph paragraph in body.Paragraphs)
                    {
                        foreach (InlineItem item in paragraph.Items)
                        {
                            _ = text.Append(item switch
                            {
                                Run run => run.Text,
                                TextField field => field.CachedText,
                                _ => " ",
                            });
                        }

                        _ = text.Append(' ');
                    }
                }
            }

            int words = CountWords(text.ToString());
            if (words > context.GetThreshold("maxWords") && ElementRef.TryOf(context.Slide, out ElementRef? reference))
            {
                context.Report(reference, "The slide has {words} words.", [new LintValue("words", words)]);
            }
        }
    }

    private sealed class OffBrandRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL3829",
            LintRuleTarget.Slide,
            [new LintThreshold("maxDeltaE", 1, 0, 100, "The largest CIEDE2000 difference from a theme color that still counts as that color.")]);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            if (!ElementRef.TryOf(slide, out ElementRef? slideRef))
            {
                return;
            }

            EffectiveTheme theme = slide.GetEffectiveTheme();
            HashSet<string> themeFonts = ThemeFonts(theme);
            double maxDeltaE = context.GetThreshold("maxDeltaE");
            var fonts = new List<string>();
            var colors = new List<string>();
            foreach (Shape shape in Shapes(slide))
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                fonts.Clear();
                colors.Clear();
                if (shape is AutoShape or Connector)
                {
                    (Fill? fill, LineProperties? line) = StyleContributor.FormatOf(shape, theme);
                    CheckFill(fill, theme, maxDeltaE, colors);
                    CheckFill(line?.Fill, theme, maxDeltaE, colors);
                }

                foreach (TextBody body in Bodies(shape))
                {
                    foreach (Paragraph paragraph in body.Paragraphs)
                    {
                        foreach (InlineItem item in paragraph.Items)
                        {
                            switch (item)
                            {
                                case Run run:
                                    CheckText(run.Text, run.GetEffective(), themeFonts, fonts);
                                    CheckFill(run.Text.Length > 0 ? run.GetEffective().Fill : null, theme, maxDeltaE, colors);
                                    break;
                                case TextField field:
                                    CheckText(field.CachedText, field.GetEffective(), themeFonts, fonts);
                                    CheckFill(field.CachedText.Length > 0 ? field.GetEffective().Fill : null, theme, maxDeltaE, colors);
                                    break;
                                default:
                                    break;
                            }
                        }
                    }
                }

                ElementRef target = shape.Id == 0 ? slideRef : slideRef.Append(RefStep.Shape(shape.Id));
                foreach (string font in fonts)
                {
                    context.Report(target, "The typeface {font} is not a font of the theme.", [new LintValue("font", font)]);
                }

                foreach (string color in colors)
                {
                    context.Report(target, "The color {color} is not a color of the theme.", [new LintValue("color", color)]);
                }
            }
        }

        private static HashSet<string> ThemeFonts(EffectiveTheme theme)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            FontScheme scheme = theme.Fonts;
            foreach (ThemeFontCollection collection in (ReadOnlySpan<ThemeFontCollection>)[scheme.Major, scheme.Minor])
            {
                _ = names.Add(collection.Latin.Typeface);
                _ = names.Add(collection.EastAsian.Typeface);
                _ = names.Add(collection.ComplexScript.Typeface);
                foreach (ScriptFont script in collection.Scripts)
                {
                    _ = names.Add(script.Typeface);
                }
            }

            return names;
        }

        private static void CheckText(string text, EffectiveRunProperties run, HashSet<string> themeFonts, List<string> found)
        {
            if (text.Length == 0)
            {
                return;
            }

            var slots = new FontSlot[text.Length];
            CoreUnicode.ClassifyFontSlots(text, slots, run.Language, run.AlternateLanguage, run.Symbol is not null);
            for (int i = 0; i < text.Length; i++)
            {
                string typeface = slots[i] switch
                {
                    FontSlot.Latin => run.Latin.Typeface,
                    FontSlot.EastAsian => run.EastAsian.Typeface,
                    FontSlot.ComplexScript => run.ComplexScript.Typeface,
                    _ => string.Empty,
                };
                if (typeface.Length > 0 && !themeFonts.Contains(typeface) && !found.Exists(name => string.Equals(name, typeface, StringComparison.OrdinalIgnoreCase)))
                {
                    found.Add(typeface);
                }
            }
        }

        private static void CheckFill(Fill? fill, EffectiveTheme theme, double maxDeltaE, List<string> found)
        {
            if (fill is SolidFill solid)
            {
                CheckColor(solid.Color, theme, maxDeltaE, found);
            }
            else if (fill is GradientFill gradient)
            {
                foreach (GradientStop stop in gradient.Stops)
                {
                    CheckColor(stop.Color, theme, maxDeltaE, found);
                }
            }
        }

        private static void CheckColor(ColorSpec color, EffectiveTheme theme, double maxDeltaE, List<string> found)
        {
            if (color.Kind == ColorKind.Scheme)
            {
                return;
            }

            ColorF resolved = theme.Resolve(color);
            if (theme.NearestSlot(resolved).DeltaE <= maxDeltaE)
            {
                return;
            }

            string hex = string.Create(CultureInfo.InvariantCulture, $"#{Channel(resolved.R):X2}{Channel(resolved.G):X2}{Channel(resolved.B):X2}");
            if (!found.Contains(hex))
            {
                found.Add(hex);
            }
        }

        private static int Channel(float value)
        {
            return (int)Math.Round(Math.Clamp(value, 0f, 1f) * 255.0, MidpointRounding.AwayFromZero);
        }
    }
}
