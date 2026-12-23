// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.RichText;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>A bullet or number at the start of a paragraph.</summary>
/// <param name="Glyph">The first glyph, whose font and color it has.</param>
/// <param name="Length">The number of glyphs up to the text, the space included.</param>
/// <param name="Character">The bullet, or <see langword="null"/> for a number.</param>
/// <param name="Scheme">How the number is written.</param>
/// <param name="Number">The number.</param>
/// <param name="IsFont">Whether the character has its meaning only in its font, such as Wingdings.</param>
/// <param name="IsClear">Whether nothing else starts like this. A dash, a letter or a number can also start a sentence.</param>
internal sealed record ListMarker(GlyphBox Glyph, int Length, string? Character, AutoNumberScheme Scheme, int Number, bool IsFont, bool IsClear)
{
    /// <summary>Gets the number at which a list starts whose items count on from there.</summary>
    public int StartAt { get; init; } = Number;
}

/// <summary>Finds bullets and numbers at the start of paragraphs (spec 31 FR-IMP-315).</summary>
internal static class BulletDetector
{
    // Larger numbers at the start of a line are years and amounts.
    private const int MaxNumberDigits = 3;
    private const int MaxRomanLetters = 7;
    private const int MaxLevel = 8;

    // The text of an item starts farther away than the next word would, relative to the size.
    private const double WideGap = 0.5;

    // Section 6.5 step 5: starts that differ by less are the same.
    private const double LevelTolerance = 0.5;

    private const string Bullets =
        "\u2022\u2023\u2043\u204C\u204D\u2219\u25A0\u25A1\u25AA\u25AB\u25AC\u25B6\u25B8\u25BA\u25C6\u25C7\u25CA\u25CB\u25CF\u25D8\u25D9\u25E6\u2605\u2606"
        + "\u2610\u2611\u2612\u2713\u2714\u2715\u2716\u2717\u2718\u2726\u2740\u2751\u2752\u2756\u2794\u2798\u279C\u27A2\u27A4\u27A8\u2B1D\u2B25\u2B29\u00B7\u30FB";

    // Signs that are bullets only when more speaks for it. The letter "o" of Courier New is a bullet of Office.
    private const string WeakBullets = "-\u2010\u2011\u2012\u2013\u2014\u2212*+>\u2192\u21D2\u00BB\u203Ao";

    private enum Style
    {
        ParenBoth,
        ParenRight,
        Period,
    }

    /// <summary>Finds what a line starts with if it is an item of a list.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The bullet or number, or <see langword="null"/>.</returns>
    public static ListMarker? Find(TextLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        IReadOnlyList<GlyphBox> glyphs = line.Glyphs;
        string token = string.Empty;
        int count = 0;
        while (count < glyphs.Count && !glyphs[count].IsSpace)
        {
            token += glyphs[count++].Text;
            if (token.Length > MaxRomanLetters + 2)
            {
                return null;
            }
        }

        // Something must follow, and the marker is no part of a word.
        if (token.Length == 0 || count + 1 >= glyphs.Count)
        {
            return null;
        }

        GlyphBox first = glyphs[0];
        if (token.Length == 1)
        {
            char c = token[0];
            bool isFont = c is >= '\uE000' and <= '\uF8FF';
            if (isFont || Bullets.Contains(c, StringComparison.Ordinal))
            {
                // Symbol fonts have their characters at U+F000 (OpenType cmap, platform 3 encoding 0); files name them without it.
                string character = c is >= '\uF020' and <= '\uF0FF' ? ((char)(c - 0xF000)).ToString() : token;
                return new ListMarker(first, count + 1, character, AutoNumberScheme.Unknown, 0, isFont, IsClear: true);
            }

            return WeakBullets.Contains(c, StringComparison.Ordinal)
                ? new ListMarker(first, count + 1, token, AutoNumberScheme.Unknown, 0, IsFont: false, IsClear: false) : null;
        }

        return ReadNumber(token) is { } number ? new ListMarker(first, count + 1, null, number.Scheme, number.Number, IsFont: false, IsClear: false) : null;
    }

    /// <summary>Reads the label of an item that the structure of the document names; any sign can be a bullet there.</summary>
    /// <param name="line">The line, which begins with the label.</param>
    /// <returns>The bullet or number, or <see langword="null"/> for a label that PowerPoint does not write.</returns>
    public static ListMarker? ReadLabel(TextLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (Find(line) is { } marker)
        {
            return marker;
        }

        GlyphBox first = line.Glyphs[0];
        return line.Glyphs.Count > 2 && line.Glyphs[1].IsSpace && Rune.DecodeFromUtf16(first.Text, out Rune rune, out int length) == OperationStatus.Done && length == first.Text.Length
            && !Rune.IsLetterOrDigit(rune) && !Rune.IsWhiteSpace(rune) ? new ListMarker(first, 2, first.Text, AutoNumberScheme.Unknown, 0, IsFont: false, IsClear: true) : null;
    }

    /// <summary>Tells whether a line starts an item of a list.</summary>
    /// <param name="line">The line.</param>
    /// <param name="isAfterShortLine">Whether the line in front of it does not fill the block.</param>
    /// <param name="isInList">Whether the paragraph in front of it is an item.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool StartsItem(TextLine line, bool isAfterShortLine, bool isInList)
    {
        return Find(line) is { } marker && (marker.IsClear || isAfterShortLine || isInList || HasWideGap(line, marker));
    }

    /// <summary>Gives the paragraphs of a block their bullets, numbers and levels.</summary>
    /// <param name="paragraphs">The paragraphs.</param>
    /// <param name="separatesLists">Whether lists that start anew can be in blocks of their own.</param>
    /// <returns>The indexes of the paragraphs at which a new block must start.</returns>
    public static IReadOnlyList<int> Apply(IReadOnlyList<TextParagraph> paragraphs, bool separatesLists = false)
    {
        ArgumentNullException.ThrowIfNull(paragraphs);
        List<int> restarts = [];
        ListMarker?[] markers = [.. paragraphs.Select(static paragraph => paragraph.HasLabel ? ReadLabel(paragraph.Lines[0]) : Find(paragraph.Lines[0]))];
        double[] starts = [.. paragraphs.Select(static paragraph => paragraph.IsRightToLeft ? -paragraph.Lines[0].End : paragraph.Lines[0].Start)];
        int[] levels = FindLevels(paragraphs, markers, starts);
        for (int i = 0; i < levels.Length; i++)
        {
            levels[i] = paragraphs[i].ItemLevel ?? levels[i];
        }

        // The last item of each level, as long as no text of the level interrupts the list.
        var last = new ListMarker?[MaxLevel + 1];
        for (int i = 0; i < markers.Length; i++)
        {
            int level = levels[i];
            if (markers[i] is not { } marker)
            {
                // PowerPoint stops counting at a paragraph without a number.
                Array.Clear(last, 0, last.Length);
                continue;
            }

            marker = Read(marker, last[level], Next(i));
            Array.Clear(last, level + 1, MaxLevel - level);
            bool isItem = IsItem(i, marker);
            ListMarker? item = isItem ? Restart(marker, last[level]) : null;
            if (item is null && isItem && separatesLists)
            {
                restarts.Add(i);
                Array.Clear(last);
                item = marker;
            }

            if (item is null)
            {
                last[level] = null;
                continue;
            }

            last[level] = item;
            paragraphs[i].Marker = item;
            paragraphs[i].Level = level;
        }

        return restarts;

        ListMarker? Next(int index)
        {
            for (int i = index + 1; i < markers.Length && markers[i] is not null && levels[i] >= levels[index]; i++)
            {
                if (levels[i] == levels[index])
                {
                    return markers[i];
                }
            }

            return null;
        }

        bool IsItem(int index, ListMarker marker)
        {
            if (marker.IsClear || paragraphs[index].HasLabel)
            {
                return true;
            }

            bool isInSequence = Continues(last[levels[index]], marker) || (Next(index) is { } next && Continues(marker, Read(next, marker, null)));
            bool isLetter = marker.Character is null ? marker.Scheme is not (AutoNumberScheme.ArabicPeriod or AutoNumberScheme.ArabicParenR or AutoNumberScheme.ArabicParenBoth)
                : marker.Character == "o";
            return isInSequence || (!isLetter && HasWideGap(paragraphs[index].Lines[0], marker));
        }
    }

    // PowerPoint counts neighbors with the same scheme and start; a list that starts anew right after another one of the same kind and start cannot be told apart
    // in one text box.
    private static ListMarker? Restart(ListMarker marker, ListMarker? last)
    {
        return marker.Character is not null || last is null || last.Scheme != marker.Scheme ? marker
            : last.Number + 1 == marker.Number ? marker with { StartAt = last.StartAt }
            : last.StartAt == marker.Number ? null : marker;
    }

    private static bool Continues(ListMarker? last, ListMarker marker)
    {
        return last is not null && (marker.Character is not null ? last.Character == marker.Character : last.Scheme == marker.Scheme && last.Number + 1 == marker.Number);
    }

    // "i." is a letter after "h." and a Roman number before "ii."; the neighbors tell which.
    private static ListMarker Read(ListMarker marker, ListMarker? last, ListMarker? next)
    {
        if (marker.Character is not null || GetRoman(marker) is not { } roman)
        {
            return marker;
        }

        ListMarker other = marker with { Scheme = roman.Scheme, Number = roman.Number, StartAt = roman.Number };
        return Continues(last, marker) ? marker
            : Continues(last, other) || (next is not null && (Continues(other, next) || (GetRoman(next) is { } after && after.Scheme == other.Scheme && after.Number == other.Number + 1)))
            || (roman.Number == 1 && !(next is not null && Continues(marker, next))) ? other : marker;
    }

    private static (AutoNumberScheme Scheme, int Number)? GetRoman(ListMarker marker)
    {
        AutoNumberScheme scheme = marker.Scheme switch
        {
            AutoNumberScheme.AlphaLcPeriod => AutoNumberScheme.RomanLcPeriod,
            AutoNumberScheme.AlphaLcParenR => AutoNumberScheme.RomanLcParenR,
            AutoNumberScheme.AlphaLcParenBoth => AutoNumberScheme.RomanLcParenBoth,
            AutoNumberScheme.AlphaUcPeriod => AutoNumberScheme.RomanUcPeriod,
            AutoNumberScheme.AlphaUcParenR => AutoNumberScheme.RomanUcParenR,
            AutoNumberScheme.AlphaUcParenBoth => AutoNumberScheme.RomanUcParenBoth,
            _ => AutoNumberScheme.Unknown,
        };
        return scheme != AutoNumberScheme.Unknown && ReadRoman(((char)('a' + marker.Number - 1)).ToString()) is { } number ? (scheme, number) : null;
    }

    private static (AutoNumberScheme Scheme, int Number)? ReadNumber(string token)
    {
        if (token[^1] is not ('.' or ')'))
        {
            return null;
        }

        Style style = token[^1] == '.' ? Style.Period : token[0] == '(' ? Style.ParenBoth : Style.ParenRight;
        string body = token[(style == Style.ParenBoth ? 1 : 0)..^1];
        if (body.Length == 0)
        {
            return null;
        }

        if (body.Length <= MaxNumberDigits && body.All(char.IsAsciiDigit))
        {
            // "0." and "01." are not numbers that PowerPoint writes.
            return body[0] == '0' ? null : (Pick(style, AutoNumberScheme.ArabicParenBoth, AutoNumberScheme.ArabicParenR, AutoNumberScheme.ArabicPeriod), int.Parse(body, CultureInfo.InvariantCulture));
        }

        bool isLower = body.All(char.IsAsciiLetterLower);
        if (!isLower && !body.All(char.IsAsciiLetterUpper))
        {
            return null;
        }

        if (body.Length == 1)
        {
            return isLower
                ? (Pick(style, AutoNumberScheme.AlphaLcParenBoth, AutoNumberScheme.AlphaLcParenR, AutoNumberScheme.AlphaLcPeriod), body[0] - 'a' + 1)
                : (Pick(style, AutoNumberScheme.AlphaUcParenBoth, AutoNumberScheme.AlphaUcParenR, AutoNumberScheme.AlphaUcPeriod), body[0] - 'A' + 1);
        }

        return ReadRoman(body.ToLowerInvariant()) is not { } number ? null
            : isLower ? (Pick(style, AutoNumberScheme.RomanLcParenBoth, AutoNumberScheme.RomanLcParenR, AutoNumberScheme.RomanLcPeriod), number)
            : (Pick(style, AutoNumberScheme.RomanUcParenBoth, AutoNumberScheme.RomanUcParenR, AutoNumberScheme.RomanUcPeriod), number);
    }

    private static AutoNumberScheme Pick(Style style, AutoNumberScheme parenBoth, AutoNumberScheme parenRight, AutoNumberScheme period)
    {
        return style switch
        {
            Style.ParenBoth => parenBoth,
            Style.ParenRight => parenRight,
            _ => period,
        };
    }

    // Reads a Roman number up to 89 that is written as it should be. Larger ones look like words ("mix", "did").
    private static int? ReadRoman(string text)
    {
        if (text.Length > MaxRomanLetters)
        {
            return null;
        }

        ReadOnlySpan<string> tens = ["", "x", "xx", "xxx", "xl", "l", "lx", "lxx", "lxxx"];
        ReadOnlySpan<string> ones = ["", "i", "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix"];
        for (int ten = 0; ten < tens.Length; ten++)
        {
            for (int one = 0; one < ones.Length; one++)
            {
                if (tens[ten].Length + ones[one].Length == text.Length && text.StartsWith(tens[ten], StringComparison.Ordinal) && text.EndsWith(ones[one], StringComparison.Ordinal))
                {
                    int number = (10 * ten) + one;
                    return number == 0 ? null : number;
                }
            }
        }

        return null;
    }

    private static bool HasWideGap(TextLine line, ListMarker marker)
    {
        GlyphBox space = line.Glyphs[marker.Length - 1];
        return space.End - space.Start >= WideGap * line.Size;
    }

    // The starts of the items form groups; the leftmost group is the first level.
    private static int[] FindLevels(IReadOnlyList<TextParagraph> paragraphs, ListMarker?[] markers, double[] starts)
    {
        int[] levels = new int[markers.Length];
        int level = -1;
        double reach = double.NegativeInfinity;
        foreach (int i in Enumerable.Range(0, markers.Length).Where(i => markers[i] is not null).OrderBy(i => starts[i]))
        {
            if (starts[i] > reach)
            {
                level = Math.Min(level + 1, MaxLevel);
            }

            reach = starts[i] + (LevelTolerance * paragraphs[i].Lines[0].Size);
            levels[i] = level;
        }

        return levels;
    }
}
