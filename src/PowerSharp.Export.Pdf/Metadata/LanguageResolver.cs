// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Metadata;

/// <summary>
/// Resolves the document language for the catalog <c>/Lang</c> and <c>dc:language</c> (spec 27 FR-PDF-277, SR-PDF-006): the language of the
/// options, else the language of the presentation's <c>defaultTextStyle</c> level-1 run, else the language of the first text run, each as a
/// BCP 47 tag. A profile that needs a language (PDF/UA, WTPDF and PDF/A level a) fails with <c>PS2724</c> when none is known.
/// </summary>
/// <remarks>
/// <para>
/// A candidate counts as known when it is a well-formed BCP 47 tag (RFC 5646 section 2.1, <see cref="IsWellFormed"/>) other than the
/// placeholders <c>und</c> (undetermined) and <c>x-none</c> (Word's "no language"), which say that the language is not known. The tag is
/// written as given, without surrounding white space and without a change of case: BCP 47 compares tags without regard to case.
/// </para>
/// <para>
/// A language from the document (the style and the run) that is not usable is skipped, because documents carry such values and the
/// export should not fail for them. A language that the caller set in the options and that is not well-formed is a mistake of the caller,
/// so <see cref="Resolve(string?, string?, string?)"/> throws <see cref="ArgumentException"/> for it, as <c>PdfExportOptions.Validate</c> does for other bad
/// options.
/// </para>
/// </remarks>
internal static class LanguageResolver
{
    // The irregular grandfathered tags of RFC 5646 section 2.2.8; their shape is not that of a language tag, so they are listed.
    private static readonly string[] s_irregularTags =
    [
        "en-GB-oed", "i-ami", "i-bnn", "i-default", "i-enochian", "i-hak", "i-klingon", "i-lux", "i-mingo", "i-navajo", "i-pwn", "i-tao",
        "i-tay", "i-tsu", "sgn-BE-FR", "sgn-BE-NL", "sgn-CH-DE",
    ];

    /// <summary>Resolves the language of the document.</summary>
    /// <param name="optionLanguage"><c>PdfMetadataOptions.Language</c>: a BCP 47 tag, or <see langword="null"/> or empty for the document's.</param>
    /// <param name="defaultTextStyleLanguage">The language of the level-1 run of <c>defaultTextStyle</c>, or <see langword="null"/>.</param>
    /// <param name="firstTextRunLanguage">The language of the first text run of the deck, or <see langword="null"/>.</param>
    /// <returns>The tag without surrounding white space, or <see langword="null"/> when no language is known.</returns>
    /// <exception cref="ArgumentException"><paramref name="optionLanguage"/> is not empty and not a well-formed BCP 47 tag.</exception>
    public static string? Resolve(string? optionLanguage, string? defaultTextStyleLanguage, string? firstTextRunLanguage)
    {
        string? option = optionLanguage?.Trim();
        if (!string.IsNullOrEmpty(option))
        {
            if (!IsWellFormed(option))
            {
                throw new ArgumentException("The document language is not a well-formed BCP 47 language tag.", nameof(optionLanguage));
            }

            // An explicit placeholder says that the language is unknown, and the document is not asked then.
            return IsKnown(option) ? option : null;
        }

        return Usable(defaultTextStyleLanguage) ?? Usable(firstTextRunLanguage);
    }

    /// <summary>
    /// Resolves the language and fails when a profile needs one and none is known (FR-PDF-277). Call it before the first byte is written.
    /// </summary>
    /// <param name="optionLanguage"><c>PdfMetadataOptions.Language</c>, or <see langword="null"/>.</param>
    /// <param name="defaultTextStyleLanguage">The language of the level-1 run of <c>defaultTextStyle</c>, or <see langword="null"/>.</param>
    /// <param name="firstTextRunLanguage">The language of the first text run of the deck, or <see langword="null"/>.</param>
    /// <param name="languageRequired">Whether the profile needs a language: PDF/UA, WTPDF or PDF/A level a.</param>
    /// <param name="profile">The name of the profile for the message, for example <c>PDF/UA-1</c>.</param>
    /// <param name="reporter">The reporter that receives <c>PS2724</c>, or <see langword="null"/> for none.</param>
    /// <returns>The tag, or <see langword="null"/> when none is known and the profile does not need one.</returns>
    /// <exception cref="ArgumentException"><paramref name="optionLanguage"/> is not empty and not a well-formed BCP 47 tag.</exception>
    /// <exception cref="PdfExportException">The profile needs a language and none is known (<c>PS2724</c>).</exception>
    public static string? Resolve(
        string? optionLanguage,
        string? defaultTextStyleLanguage,
        string? firstTextRunLanguage,
        bool languageRequired,
        string profile,
        DiagnosticsReporter? reporter)
    {
        string? language = Resolve(optionLanguage, defaultTextStyleLanguage, firstTextRunLanguage);
        if (language is null && languageRequired)
        {
            PdfExportException.Throw(
                reporter,
                DiagnosticDescriptors.DocumentLanguageUnknownForProfile,
                "Set PdfMetadataOptions.Language or give the text a language: " + MessageText.Sanitize(profile) + " needs a document language.");
        }

        return language;
    }

    /// <summary>Tells whether a text is a well-formed BCP 47 language tag (RFC 5646 section 2.1): a language tag, a private-use tag or an irregular grandfathered tag.</summary>
    /// <param name="tag">The text; matched without regard to case.</param>
    /// <returns><see langword="true"/> when the text is well formed; the tag need not be registered.</returns>
    public static bool IsWellFormed(string? tag)
    {
        if (string.IsNullOrEmpty(tag))
        {
            return false;
        }

        foreach (string irregular in s_irregularTags)
        {
            if (string.Equals(tag, irregular, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string[] parts = tag.Split('-');
        foreach (string part in parts)
        {
            if (part.Length is 0 or > 8 || !IsAlphanumeric(part))
            {
                return false;
            }
        }

        int count = parts.Length;
        string first = parts[0];
        if (first.Length == 1)
        {
            // Private use alone: "x" followed by at least one subtag.
            return IsPrivateUseSingleton(first) && count > 1;
        }

        // language = 2*3ALPHA ["-" extlang: up to three 3ALPHA] / 4ALPHA (reserved) / 5*8ALPHA (registered)
        if (!IsAllLetters(first))
        {
            return false;
        }

        int index = 1;
        if (first.Length is 2 or 3)
        {
            int extlangs = 0;
            while (index < count && extlangs < 3 && parts[index].Length == 3 && IsAllLetters(parts[index]))
            {
                index++;
                extlangs++;
            }
        }

        // ["-" script] ["-" region]
        if (index < count && parts[index].Length == 4 && IsAllLetters(parts[index]))
        {
            index++;
        }

        if (index < count && ((parts[index].Length == 2 && IsAllLetters(parts[index])) || (parts[index].Length == 3 && IsAllDigits(parts[index]))))
        {
            index++;
        }

        // *("-" variant)
        while (index < count && IsVariant(parts[index]))
        {
            index++;
        }

        // *("-" extension): a singleton other than "x" and one or more subtags of two to eight characters
        while (index < count && parts[index].Length == 1 && !IsPrivateUseSingleton(parts[index]))
        {
            index++;
            int subtags = 0;
            while (index < count && parts[index].Length >= 2)
            {
                index++;
                subtags++;
            }

            if (subtags == 0)
            {
                return false;
            }
        }

        // ["-" privateuse]: "x" and at least one subtag
        if (index < count && IsPrivateUseSingleton(parts[index]))
        {
            return index + 1 < count;
        }

        return index == count;
    }
    private static string? Usable(string? candidate)
    {
        string? tag = candidate?.Trim();
        return !string.IsNullOrEmpty(tag) && IsWellFormed(tag) && IsKnown(tag) ? tag : null;
    }

    private static bool IsKnown(string tag)
    {
        return !string.Equals(tag, "und", StringComparison.OrdinalIgnoreCase) && !string.Equals(tag, "x-none", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsVariant(string subtag)
    {
        return subtag.Length is >= 5 and <= 8 || (subtag.Length == 4 && char.IsAsciiDigit(subtag[0]));
    }

    private static bool IsPrivateUseSingleton(string subtag)
    {
        return subtag.Length == 1 && char.ToLowerInvariant(subtag[0]) == 'x';
    }
    private static bool IsAlphanumeric(string text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return text.Length > 0;
    }

    private static bool IsAllLetters(string text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiLetter(c))
            {
                return false;
            }
        }

        return text.Length > 0;
    }

    private static bool IsAllDigits(string text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return text.Length > 0;
    }
}
