// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// The default case conversion and case folding algorithms of the Unicode Standard (section 3.13) with the full case mappings of
/// UnicodeData.txt and SpecialCasing.txt, selected by the language of the text (chapter 12 section 6.3, FR-LYT-114 and FR-LYT-192).
/// </summary>
/// <remarks>
/// <para>
/// The data are the tables generated from the pinned Unicode Character Database, not <see cref="string.ToUpperInvariant"/>
/// and its relatives, which are simple mappings that depend on the platform and the globalization mode. The result of this class is
/// culture-invariant: only the <see cref="UcdCasingLanguage"/> argument selects a tailoring.
/// </para>
/// <para>
/// The unconditional full mappings apply to every language (U+00DF becomes "SS" in upper case). SpecialCasing.txt adds the context
/// conditions Final_Sigma (U+03A3 at the end of a word becomes U+03C2), After_Soft_Dotted and More_Above (Lithuanian keeps the dot
/// of a lower-case i under an accent and drops it in upper case), After_I and Not_Before_Dot (Turkish and Azerbaijani: I and
/// U+0307) and the language mappings of U+0130 and U+0069; the language selects which of them apply. Characters outside the
/// conditions map as in every language. A surrogate that is not part of a pair is kept unchanged. The conditions look at the
/// original text, never at the mapped text.
/// </para>
/// <para>
/// Title case needs word boundaries (UAX #29): <see cref="ToTitle(string, UcdCasingLanguage)"/> treats the whole text as one word, so a caller
/// that maps running text passes the words one by one.
/// </para>
/// </remarks>
internal static class CaseMapping
{
    private const char CombiningDotAbove = '\U00000307';
    private const int CombiningClassAbove = 230;

    private enum Operation
    {
        Lower,
        Upper,
        Title,
        Fold,
    }

    /// <summary>Gets the language of a language tag for the case mappings: the primary subtag, case-insensitive, "tr", "az" or "lt"; any other language is <see cref="UcdCasingLanguage.Any"/>.</summary>
    /// <param name="languageTag">A BCP 47 tag such as "tr-TR"; "_" separates like "-"; empty selects no tailoring.</param>
    /// <returns>The language.</returns>
    public static UcdCasingLanguage GetLanguage(ReadOnlySpan<char> languageTag)
    {
        int end = languageTag.IndexOfAny('-', '_');
        ReadOnlySpan<char> primary = end < 0 ? languageTag : languageTag[..end];
        if (primary.Equals("tr", StringComparison.OrdinalIgnoreCase))
        {
            return UcdCasingLanguage.Tr;
        }

        if (primary.Equals("az", StringComparison.OrdinalIgnoreCase))
        {
            return UcdCasingLanguage.Az;
        }

        return primary.Equals("lt", StringComparison.OrdinalIgnoreCase) ? UcdCasingLanguage.Lt : UcdCasingLanguage.Any;
    }

    /// <summary>Converts text to lower case (Unicode Standard D139).</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="language">The language of the text.</param>
    /// <returns>The converted text; <paramref name="text"/> itself when nothing changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string ToLower(string text, UcdCasingLanguage language = UcdCasingLanguage.Any)
    {
        return Apply(text, Operation.Lower, language);
    }

    /// <summary>Converts text to upper case (Unicode Standard D140).</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="language">The language of the text.</param>
    /// <returns>The converted text; <paramref name="text"/> itself when nothing changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string ToUpper(string text, UcdCasingLanguage language = UcdCasingLanguage.Any)
    {
        return Apply(text, Operation.Upper, language);
    }

    /// <summary>Converts text to title case as one word (Unicode Standard D141): the first cased character takes its title case mapping, all other characters their lower case mapping.</summary>
    /// <param name="text">The text, UTF-16; one word.</param>
    /// <param name="language">The language of the text.</param>
    /// <returns>The converted text; <paramref name="text"/> itself when nothing changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string ToTitle(string text, UcdCasingLanguage language = UcdCasingLanguage.Any)
    {
        return Apply(text, Operation.Title, language);
    }

    /// <summary>Folds the case of text (full case folding, Unicode Standard D145): the C and F lines of CaseFolding.txt; Turkish and Azerbaijani use the T lines for I and U+0130.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="language">The language of the text; only "tr" and "az" differ.</param>
    /// <returns>The folded text; <paramref name="text"/> itself when nothing changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string Fold(string text, UcdCasingLanguage language = UcdCasingLanguage.Any)
    {
        return Apply(text, Operation.Fold, language);
    }

    /// <summary>Converts text to lower case.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="language">The language of the text.</param>
    /// <returns>The converted text.</returns>
    public static string ToLower(ReadOnlySpan<char> text, UcdCasingLanguage language = UcdCasingLanguage.Any)
    {
        return Apply(text, Operation.Lower, language);
    }

    /// <summary>Converts text to upper case.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="language">The language of the text.</param>
    /// <returns>The converted text.</returns>
    public static string ToUpper(ReadOnlySpan<char> text, UcdCasingLanguage language = UcdCasingLanguage.Any)
    {
        return Apply(text, Operation.Upper, language);
    }

    /// <summary>Converts text to upper case and tells which character each code unit of the result comes from.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="sources">
    /// The index in <paramref name="text"/> of the character that each code unit of the result comes from, followed by the length of
    /// <paramref name="text"/>; empty when nothing changes.
    /// </param>
    /// <returns>The converted text; <paramref name="text"/> itself when nothing changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    internal static string ToUpper(string text, UcdCasingLanguage language, out int[] sources)
    {
        ArgumentNullException.ThrowIfNull(text);
        PooledBuffer<char> output = new(text.Length + 8);
        PooledBuffer<int> indexes = new(text.Length + 9);
        try
        {
            for (int i = 0; i < text.Length;)
            {
                bool pair = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
                int length = pair ? 2 : 1;
                int codePoint = pair ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i];
                AppendMapped(text, i, length, codePoint, UcdCaseKind.Uppercase, language, ref output);
                while (indexes.Count < output.Count)
                {
                    // A character that keeps its length keeps its offsets, so that the halves of a surrogate pair stay apart.
                    int unit = indexes.Count;
                    indexes.Add(pair && unit > 0 && indexes.Span[unit - 1] == i && char.IsLowSurrogate(output.Span[unit]) ? i + 1 : i);
                }

                i += length;
            }

            if (output.Span.SequenceEqual(text))
            {
                sources = [];
                return text;
            }

            indexes.Add(text.Length);
            sources = indexes.Span.ToArray();
            return new string(output.Span);
        }
        finally
        {
            output.Dispose();
            indexes.Dispose();
        }
    }
    private static string Apply(string text, Operation operation, UcdCasingLanguage language)
    {
        ArgumentNullException.ThrowIfNull(text);
        PooledBuffer<char> output = new(text.Length + 8);
        try
        {
            Map(text, operation, language, ref output);
            return output.Span.SequenceEqual(text) ? text : new string(output.Span);
        }
        finally
        {
            output.Dispose();
        }
    }

    private static string Apply(ReadOnlySpan<char> text, Operation operation, UcdCasingLanguage language)
    {
        PooledBuffer<char> output = new(text.Length + 8);
        try
        {
            Map(text, operation, language, ref output);
            return new string(output.Span);
        }
        finally
        {
            output.Dispose();
        }
    }

    private static void Map(ReadOnlySpan<char> text, Operation operation, UcdCasingLanguage language, ref PooledBuffer<char> output)
    {
        bool titleStarted = false;
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            int codePoint = c;
            int length = 1;
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                codePoint = char.ConvertToUtf32(c, text[i + 1]);
                length = 2;
            }

            if (operation == Operation.Fold)
            {
                AppendFolded(codePoint, language, ref output);
            }
            else
            {
                UcdCaseKind kind = operation switch
                {
                    Operation.Upper => UcdCaseKind.Uppercase,
                    Operation.Title when !titleStarted && UnicodeTables.IsCased(codePoint) => UcdCaseKind.Titlecase,
                    _ => UcdCaseKind.Lowercase,
                };

                if (kind == UcdCaseKind.Titlecase)
                {
                    titleStarted = true;
                }

                if (codePoint < 0x80 && language == UcdCasingLanguage.Any)
                {
                    AppendAscii(codePoint, kind, ref output);
                }
                else
                {
                    AppendMapped(text, i, length, codePoint, kind, language, ref output);
                }
            }

            i += length;
        }
    }

    private static void AppendAscii(int codePoint, UcdCaseKind kind, ref PooledBuffer<char> output)
    {
        char result = (char)codePoint;
        if (kind == UcdCaseKind.Lowercase)
        {
            if (codePoint is >= 'A' and <= 'Z')
            {
                result = (char)(codePoint + ('a' - 'A'));
            }
        }
        else if (codePoint is >= 'a' and <= 'z')
        {
            // Title case and upper case agree for ASCII.
            result = (char)(codePoint - ('a' - 'A'));
        }

        output.Add(result);
    }

    private static void AppendMapped(ReadOnlySpan<char> text, int index, int length, int codePoint, UcdCaseKind kind, UcdCasingLanguage language, ref PooledBuffer<char> output)
    {
        if (UnicodeTables.TryGetConditionalCasing(codePoint, out int first, out int count))
        {
            for (int entry = first; entry < first + count; entry++)
            {
                UcdCasingLanguage entryLanguage = UnicodeTables.GetConditionalCasingLanguage(entry);
                if ((entryLanguage == UcdCasingLanguage.Any || entryLanguage == language) && ContextHolds(UnicodeTables.GetConditionalCasingContext(entry), text, index, length))
                {
                    // An empty mapping removes the character.
                    AppendCodePoints(UnicodeTables.GetConditionalCasingMapping(entry, kind), ref output);
                    return;
                }
            }
        }

        if (UnicodeTables.TryGetFullCaseMapping(codePoint, kind, out ReadOnlySpan<int> mapping))
        {
            AppendCodePoints(mapping, ref output);
        }
        else
        {
            AppendCodePoint(codePoint, ref output);
        }
    }

    private static void AppendFolded(int codePoint, UcdCasingLanguage language, ref PooledBuffer<char> output)
    {
        if (language is UcdCasingLanguage.Tr or UcdCasingLanguage.Az)
        {
            // The T lines of CaseFolding.txt.
            if (codePoint == 'I')
            {
                output.Add('\U00000131');
                return;
            }

            if (codePoint == '\U00000130')
            {
                output.Add('i');
                return;
            }
        }

        if (UnicodeTables.TryGetFullCaseFolding(codePoint, out ReadOnlySpan<int> mapping))
        {
            AppendCodePoints(mapping, ref output);
        }
        else
        {
            AppendCodePoint(codePoint, ref output);
        }
    }

    private static void AppendCodePoints(ReadOnlySpan<int> codePoints, ref PooledBuffer<char> output)
    {
        foreach (int codePoint in codePoints)
        {
            AppendCodePoint(codePoint, ref output);
        }
    }

    private static void AppendCodePoint(int codePoint, ref PooledBuffer<char> output)
    {
        if (codePoint >= 0x10000)
        {
            int offset = codePoint - 0x10000;
            output.Add((char)(0xD800 + (offset >> 10)));
            output.Add((char)(0xDC00 + (offset & 0x3FF)));
        }
        else
        {
            output.Add((char)codePoint);
        }
    }

    /// <summary>Evaluates a context condition of SpecialCasing.txt (Unicode Standard section 3.13, table 3-17) for the character at <paramref name="index"/>.</summary>
    private static bool ContextHolds(UcdCasingContext context, ReadOnlySpan<char> text, int index, int length)
    {
        return context switch
        {
            UcdCasingContext.None => true,
            UcdCasingContext.FinalSigma => IsFinalSigma(text, index, length),
            UcdCasingContext.AfterSoftDotted => IsAfterSoftDotted(text, index),
            UcdCasingContext.AfterI => IsAfterI(text, index),
            UcdCasingContext.MoreAbove => IsMoreAbove(text, index + length),
            UcdCasingContext.NotBeforeDot => !IsBeforeDot(text, index + length),
            _ => false,
        };
    }

    /// <summary>Final_Sigma: a cased letter, then case-ignorable characters, come before; case-ignorable characters and a cased letter do not come after.</summary>
    private static bool IsFinalSigma(ReadOnlySpan<char> text, int index, int length)
    {
        bool casedBefore = false;
        int position = index;
        while (position > 0)
        {
            int codePoint = DecodeBefore(text, ref position);
            if (UnicodeTables.IsCaseIgnorable(codePoint))
            {
                continue;
            }

            casedBefore = UnicodeTables.IsCased(codePoint);
            break;
        }

        if (!casedBefore)
        {
            return false;
        }

        position = index + length;
        while (position < text.Length)
        {
            int codePoint = DecodeAt(text, ref position);
            if (UnicodeTables.IsCaseIgnorable(codePoint))
            {
                continue;
            }

            return !UnicodeTables.IsCased(codePoint);
        }

        return true;
    }

    /// <summary>After_Soft_Dotted: a Soft_Dotted character comes before with no character of combining class 0 or 230 between.</summary>
    private static bool IsAfterSoftDotted(ReadOnlySpan<char> text, int index)
    {
        int position = index;
        while (position > 0)
        {
            int codePoint = DecodeBefore(text, ref position);
            if (UnicodeTables.IsSoftDotted(codePoint))
            {
                return true;
            }

            int combiningClass = CombiningClass(codePoint);
            if (combiningClass is 0 or CombiningClassAbove)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>After_I: an upper-case I comes before with no character of combining class 0 or 230 between.</summary>
    private static bool IsAfterI(ReadOnlySpan<char> text, int index)
    {
        int position = index;
        while (position > 0)
        {
            int codePoint = DecodeBefore(text, ref position);
            if (codePoint == 'I')
            {
                return true;
            }

            int combiningClass = CombiningClass(codePoint);
            if (combiningClass is 0 or CombiningClassAbove)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>More_Above: a character of combining class 230 follows with no character of combining class 0 or 230 between.</summary>
    private static bool IsMoreAbove(ReadOnlySpan<char> text, int position)
    {
        while (position < text.Length)
        {
            int combiningClass = CombiningClass(DecodeAt(text, ref position));
            if (combiningClass == CombiningClassAbove)
            {
                return true;
            }

            if (combiningClass == 0)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Before_Dot: U+0307 follows, with only characters of a combining class other than 0 and 230 between.</summary>
    private static bool IsBeforeDot(ReadOnlySpan<char> text, int position)
    {
        while (position < text.Length)
        {
            int codePoint = DecodeAt(text, ref position);
            if (codePoint == CombiningDotAbove)
            {
                return true;
            }

            if (CombiningClass(codePoint) is 0 or CombiningClassAbove)
            {
                return false;
            }
        }

        return false;
    }

    private static int CombiningClass(int codePoint)
    {
        return UnicodeTables.GetCanonicalCombiningClass(codePoint);
    }

    /// <summary>Reads the code point that ends at <paramref name="position"/> and moves the position to its start.</summary>
    private static int DecodeBefore(ReadOnlySpan<char> text, ref int position)
    {
        char c = text[--position];
        if (char.IsLowSurrogate(c) && position > 0 && char.IsHighSurrogate(text[position - 1]))
        {
            position--;
            return char.ConvertToUtf32(text[position], c);
        }

        return c;
    }

    /// <summary>Reads the code point that starts at <paramref name="position"/> and moves the position behind it.</summary>
    private static int DecodeAt(ReadOnlySpan<char> text, ref int position)
    {
        char c = text[position++];
        if (char.IsHighSurrogate(c) && position < text.Length && char.IsLowSurrogate(text[position]))
        {
            return char.ConvertToUtf32(c, text[position++]);
        }

        return c;
    }
}
