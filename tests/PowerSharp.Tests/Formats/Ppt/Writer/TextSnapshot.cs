// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Lists the text of pages with the effective formatting that the binary format has, one line per paragraph and per item. Lengths are in master units and sizes in points, the
/// steps of the format, so the lists of a presentation and of its file are equal when nothing was lost. The format has no automatic font alignment, for which PowerPoint writes the
/// baseline (measured), so the two are the same here.
/// </summary>
internal static class TextSnapshot
{
    internal static string[] Of(Presentation presentation)
    {
        var lines = new List<string>();
        foreach (Slide slide in presentation.Slides)
        {
            lines.Add(Invariant($"slide {slide.Name}"));
            Add(lines, slide);
            if (slide.Notes is { } notes)
            {
                lines.Add("notes");
                Add(lines, notes);
            }
        }

        return [.. lines];
    }

    /// <summary>Lists the effective values of the levels of a style.</summary>
    internal static string[] OfStyle(SlideBase page, ListStyle style, int levels)
    {
        string[] result = new string[levels];
        for (int level = 0; level < levels; level++)
        {
            var query = new TextQuery(TextScope.OfPage(page, style), level, null, null);
            EffectiveRunProperties run = RunChains.ResolveAll(query);
            EffectiveBullet bullet = BulletResolver.Resolve(query, run, hasText: true);
            result[level] = Paragraph(ParagraphChains.Resolve(query, bullet), bullet) + " | " + RunOf(run, page.GetEffectiveTheme());
        }

        return result;
    }

    private static void Add(List<string> lines, SlideBase page)
    {
        foreach (AutoShape shape in page.Shapes.Shapes.OfType<AutoShape>())
        {
            if (shape.TextBody is not { } body || body.Paragraphs.All(static paragraph => paragraph.Items.Count == 0))
            {
                continue;
            }

            lines.Add(Invariant($" shape {shape.Placeholder?.Type}"));
            lines.AddRange(OfBody(body, page.GetEffectiveTheme()));
        }
    }

    /// <summary>Lists the text of a shape.</summary>
    internal static List<string> OfBody(TextBody body, EffectiveTheme theme)
    {
        var lines = new List<string>();
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            lines.Add("  P " + Paragraph(paragraph.GetEffective(), paragraph.GetEffectiveBullet()));
            Merge(lines, paragraph, theme);
        }

        return lines;
    }

    // Two runs next to each other with equal formatting are one in the file.
    private static void Merge(List<string> lines, Paragraph paragraph, EffectiveTheme theme)
    {
        string? last = null;
        foreach (InlineItem item in paragraph.Items)
        {
            (string text, EffectiveRunProperties run) = item switch
            {
                Run part => (part.Text, part.GetEffective()),
                TextField field => ("{" + field.Type + "}", field.GetEffective()),
                LineBreak lineBreak => ("\\v", lineBreak.GetEffective()),
                _ => throw new InvalidOperationException("An item of another type."),
            };
            if (text.Length == 0)
            {
                continue;
            }

            string format = RunOf(run, theme);
            if (item is Run && format == last)
            {
                lines[^1] = lines[^1] + text;
            }
            else
            {
                lines.Add("   R " + format + " : " + text);
            }

            last = item is Run ? format : null;
        }
    }

    private static string Paragraph(EffectiveParagraphProperties value, EffectiveBullet bullet)
    {
        long left = MasterUnits.FromLength(value.MarginLeft);
        return Invariant($"L{value.Level} {value.Alignment} left {left} first {MasterUnits.FromLength(value.MarginLeft + value.Indent)} tab {MasterUnits.FromLength(value.DefaultTabSize)} ")
            + Invariant($"line {Spacing(value.LineSpacing)} before {Spacing(value.SpaceBefore)} after {Spacing(value.SpaceAfter)} rtl {value.RightToLeft} fa {(value.FontAlignment == FontAlignment.Auto ? FontAlignment.Baseline : value.FontAlignment)} ")
            + Invariant($"wrap {value.EastAsianLineBreak} {value.LatinLineBreak} {value.HangingPunctuation} ")
            + Invariant($"tabs {string.Join(',', value.TabStops.Select(static tab => MasterUnits.FromLength(tab.Position) + tab.Alignment.ToString()))} ")
            + (bullet.Kind == BulletKind.None ? "none" : Invariant($"{bullet.Kind} {bullet.Character} {bullet.Scheme} {bullet.StartAt} {(bullet.FontFollowsText ? "" : bullet.Font?.Typeface)}"));
    }

    private static string RunOf(EffectiveRunProperties value, EffectiveTheme theme)
    {
        return Invariant($"{Math.Round((double)value.Size.Emu / Length.EmuPerPoint, MidpointRounding.AwayFromZero)} {value.Latin.Typeface} {(value.Bold ? "b" : "")}{(value.Italic ? "i" : "")}{(value.Underline == TextUnderline.None ? "" : "u")} ")
            + Invariant($"{(value.Fill is SolidFill solid ? Quantization.ToRgb24(theme.Resolve(solid.Color)).ToString() : value.Fill.GetType().Name)} {Math.Round(value.Baseline.Percent)}");
    }

    private static string Spacing(TextSpacing value)
    {
        // Nothing is nothing in both units.
        return value.Unit == TextSpacingUnit.Percent && value.Percent != default ? Invariant($"{Math.Round(value.Percent.Percent)}%") : Invariant($"{MasterUnits.FromLength(value.Points)}mu");
    }

    private static string Invariant(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }
}
