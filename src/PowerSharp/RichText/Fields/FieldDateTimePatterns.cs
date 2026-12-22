// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Spreadsheet;

namespace PowerSharp.RichText;

/// <summary>The date and time formats of one language.</summary>
/// <param name="Patterns">The patterns of <c>datetime1</c> to <c>datetime13</c>, in .NET custom format syntax.</param>
/// <param name="Names">The names of the months and days and the designators of the halves of the day, from the generated tables.</param>
internal sealed record FieldDateTimeLanguage(IReadOnlyList<string> Patterns, NumberFormatCulture Names);

/// <summary>
/// The date and time formats by language (spec 11 sections 6.4.2 and 6.4.3, FR-TXT-164). This is the one place to add languages: S11.07 replaces the entries of
/// <see cref="Default"/> with its generated table; until then it holds <c>en-US</c> only, which every other language falls back to.
/// </summary>
internal sealed class FieldDateTimePatterns
{
    /// <summary>The number of formats of a language.</summary>
    internal const int FormatCount = 13;

    private const string FallbackTag = "en-US";

    private readonly Dictionary<string, FieldDateTimeLanguage> _byTag = new(StringComparer.OrdinalIgnoreCase);
    private readonly FieldDateTimeLanguage _fallback;

    /// <summary>Initializes a table.</summary>
    /// <param name="languages">
    /// The languages by full tag. The first entry of a language subtag also serves the tags of that language that have no entry (<c>de-DE</c> serves <c>de-AT</c>). <c>en-US</c> is required.
    /// </param>
    internal FieldDateTimePatterns(IReadOnlyList<KeyValuePair<string, FieldDateTimeLanguage>> languages)
    {
        foreach ((string tag, FieldDateTimeLanguage language) in languages)
        {
            if (language.Patterns.Count != FormatCount)
            {
                throw new ArgumentException("The language " + tag + " does not have 13 date and time patterns.", nameof(languages));
            }

            _byTag.Add(tag, language);
            _ = _byTag.TryAdd(SubtagOf(tag), language);
        }

        _fallback = _byTag[FallbackTag];
    }

    /// <summary>Gets the table of the library.</summary>
    internal static FieldDateTimePatterns Default { get; } = new([new(FallbackTag, EnglishUnitedStates)]);

    /// <summary>Gets the <c>en-US</c> formats of spec 11 section 6.4.2.</summary>
    internal static FieldDateTimeLanguage EnglishUnitedStates => new(
        [
            "M/d/yyyy",
            "dddd, MMMM d, yyyy",
            "d MMMM yyyy",
            "MMMM d, yyyy",
            "d-MMM-yy",
            "MMMM yy",
            "MMM-yy",
            "M/d/yyyy h:mm tt",
            "M/d/yyyy h:mm:ss tt",
            "H:mm",
            "H:mm:ss",
            "h:mm tt",
            "h:mm:ss tt",
        ],
        NumberFormatCulture.Invariant);

    /// <summary>Finds the formats of a language: its full tag, then its language subtag, then <c>en-US</c>.</summary>
    /// <param name="tag">The BCP 47 tag, or <see langword="null"/>.</param>
    /// <returns>The formats.</returns>
    internal FieldDateTimeLanguage Find(string? tag)
    {
        if (string.IsNullOrEmpty(tag))
        {
            return _fallback;
        }

        return _byTag.TryGetValue(tag, out FieldDateTimeLanguage? exact) || _byTag.TryGetValue(SubtagOf(tag), out exact) ? exact : _fallback;
    }

    private static string SubtagOf(string tag)
    {
        int end = tag.IndexOf('-', StringComparison.Ordinal);
        return end < 0 ? tag : tag[..end];
    }
}
