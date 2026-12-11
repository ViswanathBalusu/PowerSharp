// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The syntax check for language tags (BCP 47, RFC 5646 section 2.1), used for <c>ST_Lang</c> values (FR-CORE-286).
/// </summary>
/// <remarks>
/// Only the syntax is checked, as the ABNF of RFC 5646 defines it: subtags of the right length and character class in
/// the right order. The IANA language subtag registry is not consulted, so "xx-YY" is well-formed, and duplicate
/// variants or extension singletons (which make a tag invalid but not ill-formed) are accepted. The check is ASCII
/// only, case-insensitive and independent of the current culture.
/// </remarks>
public static class LanguageTag
{
    private const int MaxSubtagLength = 8;

    // The irregular grandfathered tags of RFC 5646 section 2.2.8. The regular ones (art-lojban, zh-min-nan and so on)
    // fit the langtag syntax and need no list.
    private static readonly string[] s_irregularGrandfathered =
    [
        "en-gb-oed",
        "i-ami",
        "i-bnn",
        "i-default",
        "i-enochian",
        "i-hak",
        "i-klingon",
        "i-lux",
        "i-mingo",
        "i-navajo",
        "i-pwn",
        "i-tao",
        "i-tay",
        "i-tsu",
        "sgn-be-fr",
        "sgn-be-nl",
        "sgn-ch-de",
    ];

    /// <summary>Tells whether a text is a well-formed BCP 47 language tag.</summary>
    /// <param name="tag">The text, which is not trimmed: whitespace makes it ill-formed.</param>
    /// <returns>
    /// <see langword="true"/> for a langtag ("en", "en-US", "zh-Hant-TW", "sl-rozaj-biske", "de-DE-u-co-phonebk"), a
    /// private-use tag ("x-private") or a grandfathered tag ("i-klingon", "en-GB-oed"); <see langword="false"/>
    /// otherwise, including the empty text and the four-digit hexadecimal language codes ("0409") of the first
    /// edition of ECMA-376.
    /// </returns>
    public static bool IsWellFormed(ReadOnlySpan<char> tag)
    {
        if (tag.IsEmpty || !HasValidShape(tag))
        {
            return false;
        }

        foreach (string irregular in s_irregularGrandfathered)
        {
            if (tag.Equals(irregular, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        int position = 0;
        ReadOnlySpan<char> current = NextSubtag(tag, ref position);
        if (IsPrivateUseSingleton(current))
        {
            return HasSubtag(NextSubtag(tag, ref position));
        }

        // language = 2*3ALPHA ["-" extlang] / 4ALPHA / 5*8ALPHA
        if (current.Length < 2 || !IsAlpha(current))
        {
            return false;
        }

        bool hasExtlangSlot = current.Length <= 3;
        current = NextSubtag(tag, ref position);

        // extlang = 3ALPHA *2("-" 3ALPHA)
        if (hasExtlangSlot)
        {
            for (int count = 0; count < 3 && current.Length == 3 && IsAlpha(current); count++)
            {
                current = NextSubtag(tag, ref position);
            }
        }

        // script = 4ALPHA
        if (current.Length == 4 && IsAlpha(current))
        {
            current = NextSubtag(tag, ref position);
        }

        // region = 2ALPHA / 3DIGIT
        if ((current.Length == 2 && IsAlpha(current)) || (current.Length == 3 && IsDigit(current)))
        {
            current = NextSubtag(tag, ref position);
        }

        // variant = 5*8alphanum / (DIGIT 3alphanum)
        while (current.Length >= 5 || (current.Length == 4 && current[0] >= '0' && current[0] <= '9'))
        {
            current = NextSubtag(tag, ref position);
        }

        // extension = singleton 1*("-" (2*8alphanum))
        while (current.Length == 1 && !IsPrivateUseSingleton(current))
        {
            current = NextSubtag(tag, ref position);
            int subtags = 0;
            while (current.Length >= 2)
            {
                subtags++;
                current = NextSubtag(tag, ref position);
            }

            if (subtags == 0)
            {
                return false;
            }
        }

        // privateuse = "x" 1*("-" (1*8alphanum))
        if (IsPrivateUseSingleton(current))
        {
            return HasSubtag(NextSubtag(tag, ref position));
        }

        return current.IsEmpty;
    }

    // Every character is an ASCII letter, digit or '-', and every subtag between hyphens has 1 to 8 characters.
    private static bool HasValidShape(ReadOnlySpan<char> tag)
    {
        int subtagLength = 0;
        foreach (char c in tag)
        {
            if (c == '-')
            {
                if (subtagLength == 0)
                {
                    return false;
                }

                subtagLength = 0;
            }
            else if (IsAsciiLetter(c) || (c >= '0' && c <= '9'))
            {
                if (++subtagLength > MaxSubtagLength)
                {
                    return false;
                }
            }
            else
            {
                return false;
            }
        }

        return subtagLength != 0;
    }

    // The next subtag, or an empty span at the end of the tag (HasValidShape guarantees that no subtag is empty).
    private static ReadOnlySpan<char> NextSubtag(ReadOnlySpan<char> tag, ref int position)
    {
        if (position >= tag.Length)
        {
            return default;
        }

        ReadOnlySpan<char> rest = tag.Slice(position);
        int hyphen = rest.IndexOf('-');
        if (hyphen < 0)
        {
            position = tag.Length;
            return rest;
        }

        position += hyphen + 1;
        return rest.Slice(0, hyphen);
    }

    // After the 'x' singleton of a private-use sequence at least one subtag must follow, and the rest of the tag is all private use.
    private static bool HasSubtag(ReadOnlySpan<char> subtag)
    {
        return !subtag.IsEmpty;
    }

    private static bool IsPrivateUseSingleton(ReadOnlySpan<char> subtag)
    {
        return subtag.Length == 1 && (subtag[0] == 'x' || subtag[0] == 'X');
    }

    private static bool IsAlpha(ReadOnlySpan<char> subtag)
    {
        foreach (char c in subtag)
        {
            if (!IsAsciiLetter(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDigit(ReadOnlySpan<char> subtag)
    {
        foreach (char c in subtag)
        {
            if (c < '0' || c > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAsciiLetter(char c)
    {
        return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
    }
}

public static partial class OoxmlValues
{
    /// <summary>
    /// Checks an <c>ST_Lang</c> value against the BCP 47 syntax (FR-CORE-286). The registry is not consulted
    /// (see <see cref="LanguageTag"/>).
    /// </summary>
    /// <param name="s">The text. It is not trimmed (<c>xsd:string</c>) and is returned verbatim.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: a well-formed language tag; the value is the text as given, with its case.</description></item>
    /// <item><description><see cref="ValueParseStatus.NonCanonical"/> (PS0412): a text that is not a well-formed tag, for example a first-edition hexadecimal code ("0409"), "en_US" or a tag with whitespace; the value is still the text as given, so it is written back unchanged.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the empty text.</description></item>
    /// </list>
    /// The method never returns <see cref="ValueParseStatus.Invalid"/>: a language value is kept whatever it holds.
    /// </returns>
    public static ValueParseResult<string> ParseLanguage(ReadOnlySpan<char> s)
    {
        if (s.IsEmpty)
        {
            return ValueParseResult<string>.Empty();
        }

        string value = s.ToString();
        return LanguageTag.IsWellFormed(s)
            ? ValueParseResult<string>.Ok(value)
            : new ValueParseResult<string>(value, ValueParseStatus.NonCanonical, ValueDiagnosticCodes.NonCanonicalValue);
    }
}
