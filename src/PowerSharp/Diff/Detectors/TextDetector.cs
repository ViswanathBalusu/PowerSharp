// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;

namespace PowerSharp.Diffing;

/// <summary>
/// Compares two text bodies (FR-ENH-001, FR-ENH-003): it pairs their paragraphs, reports paragraphs that only one body has, the words that changed with a ref that ends in
/// their range, and with <see cref="DiffOptions.IncludeFormatting"/> the formatting of words, paragraphs and body as entries of their own.
/// </summary>
/// <remarks>
/// Paragraphs with the same text are paired by the longest common subsequence; those between two pairs are paired in their order. When the bodies have more than
/// <see cref="MaxCells"/> pairs of paragraphs between their common start and end, only the order counts.
/// </remarks>
internal sealed class TextDetector : IChangeDetector<ITextBodyOwner>
{
    /// <summary>The most cells of the table that pairs paragraphs.</summary>
    internal const long MaxCells = 1_000_000;

    public void Detect(ITextBodyOwner before, ITextBodyOwner after, DiffOptions options, ICollection<DiffChange> changes)
    {
        IReadOnlyList<Paragraph> was = before.TextBody?.Paragraphs ?? [];
        IReadOnlyList<Paragraph> now = after.TextBody?.Paragraphs ?? [];
        if (options.IncludeFormatting && before.TextBody is { } old && after.TextBody is { } young)
        {
            CompareBodies(new ChangeSink(changes, DiffElementKind.Text, ElementRef.Of(before), ElementRef.Of(after)), old.Properties, young.Properties);
        }

        var gone = new List<Paragraph>();
        foreach ((int i, int j) in Pair(was, now, options))
        {
            if (j < 0)
            {
                gone.Add(was[i]);
            }
            else if (i < 0)
            {
                changes.Add(DiffChange.Added(DiffElementKind.Text, ElementRef.Of(now[j]), ChangeSink.Quote(now[j].Text)));
            }
            else
            {
                CompareParagraphs(was[i], now[j], options, changes);
            }
        }

        foreach (Paragraph paragraph in gone)
        {
            changes.Add(DiffChange.Removed(DiffElementKind.Text, ElementRef.Of(paragraph), ChangeSink.Quote(paragraph.Text)));
        }
    }

    private static void CompareParagraphs(Paragraph before, Paragraph after, DiffOptions options, ICollection<DiffChange> changes)
    {
        var was = ElementRef.Of(before);
        var now = ElementRef.Of(after);
        foreach (TextChange change in TextDiff.Compare(before, after, options))
        {
            ElementRef from = was.WithRange(change.Before);
            ElementRef to = now.WithRange(change.After);
            if (change.Kind == TextChangeKind.Formatted)
            {
                (JsonElement old, JsonElement young) = Formats(TextDiff.FormatAt(before, change.Before.Start), TextDiff.FormatAt(after, change.After.Start));
                changes.Add(DiffChange.Changed(DiffElementKind.Text, from, to, "format", old, young));
            }
            else
            {
                changes.Add(DiffChange.Changed(
                    DiffElementKind.Text,
                    from,
                    to,
                    "text",
                    ChangeSink.Quote(before.Text[change.Before.Start..change.Before.End]),
                    ChangeSink.Quote(after.Text[change.After.Start..change.After.End])));
            }
        }

        var sink = new ChangeSink(changes, DiffElementKind.Text, was, now);
        sink.Number("level", before.Level, after.Level);
        if (options.IncludeFormatting)
        {
            ParagraphProperties a = before.Properties;
            ParagraphProperties b = after.Properties;
            sink.Text("alignment", a.Alignment?.ToString(), b.Alignment?.ToString());
            sink.Number("marginLeft", a.MarginLeft?.Emu, b.MarginLeft?.Emu);
            sink.Number("marginRight", a.MarginRight?.Emu, b.MarginRight?.Emu);
            sink.Number("indent", a.Indent?.Emu, b.Indent?.Emu);
            sink.Text("lineSpacing", a.LineSpacing?.ToString(), b.LineSpacing?.ToString());
            sink.Text("spaceBefore", a.SpaceBefore?.ToString(), b.SpaceBefore?.ToString());
            sink.Text("spaceAfter", a.SpaceAfter?.ToString(), b.SpaceAfter?.ToString());
            sink.Add(!Equals(a.Bullet, b.Bullet), "bullet", Describe(a.Bullet), Describe(b.Bullet));
            sink.Text("rightToLeft", a.RightToLeft?.ToString(), b.RightToLeft?.ToString());
        }
    }

    private static void CompareBodies(ChangeSink sink, TextBodyProperties was, TextBodyProperties now)
    {
        sink.Text("body.anchor", was.Anchor?.ToString(), now.Anchor?.ToString());
        sink.Text("body.wrap", was.Wrap?.ToString(), now.Wrap?.ToString());
        sink.Text("body.verticalType", was.VerticalType?.ToString(), now.VerticalType?.ToString());
        sink.Number("body.insetLeft", was.InsetLeft?.Emu, now.InsetLeft?.Emu);
        sink.Number("body.insetTop", was.InsetTop?.Emu, now.InsetTop?.Emu);
        sink.Number("body.insetRight", was.InsetRight?.Emu, now.InsetRight?.Emu);
        sink.Number("body.insetBottom", was.InsetBottom?.Emu, now.InsetBottom?.Emu);
        sink.Number("body.columnCount", was.ColumnCount, now.ColumnCount);
        sink.Add(!Equals(was.Autofit, now.Autofit), "body.autofit", was.Autofit?.GetType().Name, now.Autofit?.GetType().Name);
    }

    private static string? Describe(Bullet? bullet)
    {
        return bullet?.ToString();
    }

    // Each entry has the properties that differ, by the names of the members of RunProperties in camel case; one that is not declared is null.
    internal static (JsonElement Before, JsonElement After) Formats(RunProperties? was, RunProperties? now)
    {
        IReadOnlyList<string> names = RunPropertiesComparer.Default.DifferencesOf(was, now);
        return (ChangeSink.Write(json => Write(json, was)), ChangeSink.Write(json => Write(json, now)));

        void Write(Utf8JsonWriter json, RunProperties? properties)
        {
            json.WriteStartObject();
            foreach (string name in names)
            {
                json.WriteString(JsonNamingPolicy.CamelCase.ConvertName(name), properties is null ? null : ValueOf(properties, name));
            }

            json.WriteEndObject();
        }
    }

    private static string? ValueOf(RunProperties properties, string name)
    {
        return name switch
        {
            nameof(RunProperties.Size) => properties.Size?.ToString(),
            nameof(RunProperties.Bold) => Flag(properties.Bold),
            nameof(RunProperties.Italic) => Flag(properties.Italic),
            nameof(RunProperties.Underline) => properties.UnderlineRawToken ?? properties.Underline?.ToString(),
            nameof(RunProperties.Strike) => properties.StrikeRawToken ?? properties.Strike?.ToString(),
            nameof(RunProperties.Caps) => properties.CapsRawToken ?? properties.Caps?.ToString(),
            nameof(RunProperties.Spacing) => properties.Spacing?.ToString(),
            nameof(RunProperties.KerningMinSize) => properties.KerningMinSize?.ToString(),
            nameof(RunProperties.Baseline) => properties.Baseline?.ToString(),
            nameof(RunProperties.Language) => properties.Language,
            nameof(RunProperties.AlternateLanguage) => properties.AlternateLanguage,
            nameof(RunProperties.Latin) => properties.Latin?.Typeface,
            nameof(RunProperties.EastAsian) => properties.EastAsian?.Typeface,
            nameof(RunProperties.ComplexScript) => properties.ComplexScript?.Typeface,
            nameof(RunProperties.Symbol) => properties.Symbol?.Typeface,
            nameof(RunProperties.Highlight) => properties.Highlight?.ToString(),
            nameof(RunProperties.Fill) => ShapeDetector.Describe(properties.Fill),
            nameof(RunProperties.Outline) => ShapeDetector.Describe(properties.Outline),
            nameof(RunProperties.Effects) => ShapeDetector.Describe(properties.Effects),
            nameof(RunProperties.ClickHyperlink) => ShapeDetector.Describe(properties.ClickHyperlink),
            nameof(RunProperties.HoverHyperlink) => ShapeDetector.Describe(properties.HoverHyperlink),
            _ => "changed",
        };
    }

    private static string? Flag(bool? value)
    {
        return value is null ? null : value.Value ? "true" : "false";
    }

    /// <summary>Pairs paragraphs: the result has the after paragraphs in their order, and each before paragraph without a partner where it was.</summary>
    internal static List<(int Before, int After)> Pair(IReadOnlyList<Paragraph> before, IReadOnlyList<Paragraph> after, DiffOptions options)
    {
        string[] was = Texts(before, options);
        string[] now = Texts(after, options);
        var pairs = new List<(int Before, int After)>(Math.Max(was.Length, now.Length));

        int start = 0;
        while (start < was.Length && start < now.Length && string.Equals(was[start], now[start], StringComparison.Ordinal))
        {
            pairs.Add((start, start));
            start++;
        }

        int endBefore = was.Length;
        int endAfter = now.Length;
        while (endBefore > start && endAfter > start && string.Equals(was[endBefore - 1], now[endAfter - 1], StringComparison.Ordinal))
        {
            endBefore--;
            endAfter--;
        }

        int rows = endBefore - start;
        int columns = endAfter - start;
        int i = 0;
        int j = 0;
        if (rows > 0 && columns > 0 && (long)rows * columns <= MaxCells)
        {
            int[,] longest = new int[rows + 1, columns + 1];
            for (int r = rows - 1; r >= 0; r--)
            {
                for (int c = columns - 1; c >= 0; c--)
                {
                    longest[r, c] = string.Equals(was[start + r], now[start + c], StringComparison.Ordinal)
                        ? longest[r + 1, c + 1] + 1
                        : Math.Max(longest[r + 1, c], longest[r, c + 1]);
                }
            }

            int row = 0;
            int column = 0;
            while (row < rows && column < columns)
            {
                if (string.Equals(was[start + row], now[start + column], StringComparison.Ordinal))
                {
                    Between(row, column);
                    pairs.Add((start + row, start + column));
                    i = ++row;
                    j = ++column;
                }
                else if (longest[row + 1, column] >= longest[row, column + 1])
                {
                    row++;
                }
                else
                {
                    column++;
                }
            }
        }

        Between(rows, columns);
        for (int k = 0; endBefore + k < was.Length; k++)
        {
            pairs.Add((endBefore + k, endAfter + k));
        }

        return pairs;

        void Between(int toBefore, int toAfter)
        {
            for (; i < toBefore || j < toAfter; i++, j++)
            {
                pairs.Add((i < toBefore ? start + i : -1, j < toAfter ? start + j : -1));
            }
        }
    }

    private static string[] Texts(IReadOnlyList<Paragraph> paragraphs, DiffOptions options)
    {
        string[] texts = new string[paragraphs.Count];
        for (int i = 0; i < texts.Length; i++)
        {
            texts[i] = ChangeSink.Normalize(paragraphs[i].Text, options)!;
        }

        return texts;
    }
}
