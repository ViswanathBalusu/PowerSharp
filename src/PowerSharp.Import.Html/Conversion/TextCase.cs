// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Import.Html;

/// <summary>Applies <c>text-transform: lowercase</c> and <c>capitalize</c>, which DrawingML text has no property for, to the text itself (SR-IMP-070).</summary>
/// <remarks>
/// <para>The casing is that of the invariant culture, one UTF-16 unit or surrogate pair at a time, so the length of the text stays the same.</para>
/// <para>
/// Words start where UAX #29 has a word boundary before a letter. Of its rules those that matter for a first letter are implemented: letters, digits and connecting
/// punctuation belong together (WB5, WB8 to WB13b), marks and format characters belong to what they follow (WB4), and an apostrophe, period, colon or middle dot
/// between two letters does not end a word (WB6, WB7).
/// </para>
/// </remarks>
internal static class TextCase
{
    /// <summary>Changes the case of the text of one paragraph.</summary>
    /// <param name="items">The content, whose texts are replaced.</param>
    internal static void Apply(Span<HtmlInline> items)
    {
        bool isNeeded = false;
        foreach (HtmlInline item in items)
        {
            isNeeded |= item.Format.Style.TextTransform is TextTransformKind.Lowercase or TextTransformKind.Capitalize;
        }

        if (!isNeeded)
        {
            return;
        }

        // A word can go on in the next element, so its state does too.
        bool inWord = false;
        bool afterLetter = false;
        bool middle = false;
        for (int i = 0; i < items.Length; i++)
        {
            HtmlInline item = items[i];
            if (item.Text is not { } text)
            {
                inWord = false;
                middle = false;
                continue;
            }

            TextTransformKind transform = item.Format.Style.TextTransform;
            var result = new StringBuilder(text.Length);
            foreach (Rune rune in text.EnumerateRunes())
            {
                Rune shown = rune;
                if (transform == TextTransformKind.Lowercase)
                {
                    shown = Rune.ToLowerInvariant(rune);
                }

                if (Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.ConnectorPunctuation)
                {
                    bool isLetter = Rune.IsLetter(rune);
                    bool goesOn = inWord || (middle && isLetter);
                    if (!goesOn && transform == TextTransformKind.Capitalize)
                    {
                        shown = Rune.ToUpperInvariant(rune);
                    }

                    inWord = true;
                    afterLetter = isLetter;
                    middle = false;
                }
                else if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.Format))
                {
                    middle = inWord && afterLetter && rune.Value is ('\'' or '.' or ':' or '\u00B7' or '\u2018' or '\u2019' or '\u2024' or '\u2027');
                    inWord = false;
                }

                result.Append(shown);
            }

            items[i] = item with { Text = result.ToString() };
        }
    }
}
