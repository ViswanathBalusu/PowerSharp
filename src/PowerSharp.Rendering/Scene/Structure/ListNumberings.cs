// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Graphics.Tags;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Scene;

/// <summary>Finds what the labels of a list are, for the numbering of its <c>L</c> element (FR-PDF-338).</summary>
internal static class ListNumberings
{
    /// <summary>Gets the numbering of the list that a paragraph begins.</summary>
    /// <param name="body">The text.</param>
    /// <param name="first">The index of the paragraph.</param>
    /// <param name="labeled">The indexes of the paragraphs with a label.</param>
    /// <param name="visible">The indexes of the paragraphs that show text.</param>
    /// <returns>The numbering that all items share; <see cref="ListNumbering.None"/> when they do not share one, or it has no name.</returns>
    internal static ListNumbering Of(TextBody body, int first, IReadOnlySet<int> labeled, IReadOnlySet<int> visible)
    {
        EffectiveParagraphProperties values = body.Paragraphs[first].GetEffective();
        ListNumbering result = Get(values.Bullet);
        for (int i = first + 1; i < body.Paragraphs.Count && result != ListNumbering.None; i++)
        {
            if (!labeled.Contains(i))
            {
                // A paragraph without a label ends the list, unless it shows nothing.
                if (visible.Contains(i))
                {
                    break;
                }

                continue;
            }

            EffectiveParagraphProperties next = body.Paragraphs[i].GetEffective();
            if (next.Level < values.Level || (next.Level == values.Level && next.Bullet.Scheme is null != values.Bullet.Scheme is null))
            {
                break;
            }

            if (next.Level == values.Level && Get(next.Bullet) != result)
            {
                return ListNumbering.None;
            }
        }

        return result;
    }

    private static ListNumbering Get(EffectiveBullet bullet)
    {
        return bullet.Scheme is { } scheme ? Get(scheme) : Get(bullet.Character, bullet.Font?.Typeface);
    }

    private static ListNumbering Get(AutoNumberScheme scheme)
    {
        return scheme switch
        {
            AutoNumberScheme.AlphaLcParenBoth or AutoNumberScheme.AlphaLcParenR or AutoNumberScheme.AlphaLcPeriod => ListNumbering.LowerAlpha,
            AutoNumberScheme.AlphaUcParenBoth or AutoNumberScheme.AlphaUcParenR or AutoNumberScheme.AlphaUcPeriod => ListNumbering.UpperAlpha,
            AutoNumberScheme.RomanLcParenBoth or AutoNumberScheme.RomanLcParenR or AutoNumberScheme.RomanLcPeriod => ListNumbering.LowerRoman,
            AutoNumberScheme.RomanUcParenBoth or AutoNumberScheme.RomanUcParenR or AutoNumberScheme.RomanUcPeriod => ListNumbering.UpperRoman,
            AutoNumberScheme.ArabicParenBoth or AutoNumberScheme.ArabicParenR or AutoNumberScheme.ArabicPeriod or AutoNumberScheme.ArabicPlain
                or AutoNumberScheme.ArabicDbPeriod or AutoNumberScheme.ArabicDbPlain
                or AutoNumberScheme.CircleNumDbPlain or AutoNumberScheme.CircleNumWdBlackPlain or AutoNumberScheme.CircleNumWdWhitePlain => ListNumbering.Decimal,
            _ => ListNumbering.None,
        };
    }

    // The usual marks: those of Unicode, the o of Courier New and the small square of Wingdings.
    private static ListNumbering Get(string? mark, string? font)
    {
        return mark switch
        {
            "\u2022" or "\u25CF" => ListNumbering.Disc,
            "\u25CB" or "\u25E6" => ListNumbering.Circle,
            "\u25A0" or "\u25AA" => ListNumbering.Square,
            "o" when font is "Courier New" => ListNumbering.Circle,
            "\u00A7" or "\uF0A7" when font is "Wingdings" => ListNumbering.Square,
            _ => ListNumbering.None,
        };
    }
}
