// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The conditional processing of SVG (spec 14 section 6.9.1, FR-IMG-519): which child of a <c>switch</c> element renders, and whether an
/// element passes its <c>requiredFeatures</c>, <c>requiredExtensions</c> and <c>systemLanguage</c> tests.
/// </summary>
/// <remarks>
/// <para>
/// <c>requiredFeatures</c> is always true (SVG 2 removed the feature strings, and every browser answers true). <c>requiredExtensions</c>
/// is true only when it names no extension: the attribute is absent or empty, because PowerSharp supports no extension of SVG.
/// <c>systemLanguage</c> is a comma-separated list of language tags and is true when one of them matches one of the system
/// languages that the interpreter was given: they are equal ignoring ASCII case, or one is a prefix of the other followed by <c>-</c>
/// (so <c>en</c> matches <c>en-US</c> in either direction). An absent <c>systemLanguage</c> is true; an empty or blank one names no language and is
/// false.
/// </para>
/// <para>
/// The tests apply to every graphics element, not only to the children of a <c>switch</c>: the interpreter skips an element for which
/// <see cref="IsConditionTrue"/> is <see langword="false"/>. The loader drops <c>foreignObject</c> (FR-IMG-523), so a
/// <c>switch</c> whose first child is a <c>foreignObject</c> falls through to the next child, the SVG text that authors of such files
/// provide as the fallback.
/// </para>
/// </remarks>
internal static class SvgSwitch
{
    private const string FallbackLanguage = "en";

    /// <summary>
    /// Creates the system languages of an interpretation: the language of the render culture (the two-letter name, and the full name when it
    /// has a region) and <c>en</c> (spec 14 section 4.21, FR-IMG-519). The culture is a parameter, because library code never reads the culture of the host (C7).
    /// </summary>
    /// <param name="renderCulture">The culture of the render, or <see langword="null"/> for none.</param>
    /// <returns>The languages, in order of preference, without duplicates.</returns>
    internal static IReadOnlyList<string> CreateDefaultLanguages(CultureInfo? renderCulture)
    {
        return CreateDefaultLanguages(renderCulture?.Name);
    }

    /// <summary>Builds the system languages from a language tag such as <c>de-DE</c>: the tag, its primary language and English as the last resort.</summary>
    /// <param name="languageTag">The tag of the render culture, or <see langword="null"/> or empty for none.</param>
    /// <returns>The languages in order of preference, without duplicates.</returns>
    internal static IReadOnlyList<string> CreateDefaultLanguages(string? languageTag)
    {
        var languages = new List<string>(3);
        string name = languageTag?.Trim() ?? string.Empty;
        if (name.Length > 0)
        {
            int dash = name.IndexOf('-', StringComparison.Ordinal);
            string language = dash < 0 ? name : name[..dash];
            if (!string.Equals(name, language, StringComparison.OrdinalIgnoreCase))
            {
                languages.Add(name);
            }

            if (language.Length > 0)
            {
                languages.Add(language);
            }
        }

        if (!languages.Exists(static l => string.Equals(l, FallbackLanguage, StringComparison.OrdinalIgnoreCase)))
        {
            languages.Add(FallbackLanguage);
        }

        return languages;
    }

    /// <summary>Tells whether an element of <c>switch</c> is a candidate: a graphics or structural element that renders (SVG 1.1 section 5.8), not a descriptive or non-rendering one.</summary>
    /// <param name="name">The local name.</param>
    /// <returns><see langword="true"/> for <c>a</c>, <c>g</c>, <c>image</c>, <c>svg</c>, <c>switch</c>, <c>text</c>, <c>use</c> and the shapes.</returns>
    internal static bool IsCandidate(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name is "a" or "circle" or "ellipse" or "g" or "image" or "line" or "path" or "polygon" or "polyline" or "rect"
            or "svg" or "switch" or "text" or "use";
    }

    /// <summary>Selects the child of a <c>switch</c> element that renders: the first candidate for which <see cref="IsConditionTrue"/> holds (FR-IMG-519).</summary>
    /// <param name="switchElement">The <c>switch</c> element.</param>
    /// <param name="systemLanguages">The system languages of the interpretation.</param>
    /// <returns>The child, or <see langword="null"/> when none qualifies, so that nothing renders.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static SvgElement? SelectChild(SvgElement switchElement, IReadOnlyList<string> systemLanguages)
    {
        ArgumentNullException.ThrowIfNull(switchElement);
        ArgumentNullException.ThrowIfNull(systemLanguages);
        foreach (SvgElement child in switchElement.ChildElements)
        {
            if (IsCandidate(child.Name) && IsConditionTrue(child, systemLanguages))
            {
                return child;
            }
        }

        return null;
    }

    /// <summary>Evaluates the conditional processing attributes of an element: all of <c>requiredFeatures</c>, <c>requiredExtensions</c> and <c>systemLanguage</c> are true.</summary>
    /// <param name="element">The element.</param>
    /// <param name="systemLanguages">The system languages of the interpretation.</param>
    /// <returns><see langword="true"/> when the element is to be processed.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static bool IsConditionTrue(SvgElement element, IReadOnlyList<string> systemLanguages)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(systemLanguages);
        if (element.GetAttribute("requiredExtensions") is { } extensions && extensions.AsSpan().Trim(" \t\r\n\f").Length > 0)
        {
            return false;
        }

        return element.GetAttribute("systemLanguage") is not { } languages || MatchesLanguage(languages, systemLanguages);
    }

    /// <summary>Tells whether a <c>systemLanguage</c> value matches one of the system languages.</summary>
    /// <param name="value">The attribute value: language tags separated by commas.</param>
    /// <param name="systemLanguages">The system languages.</param>
    /// <returns><see langword="true"/> when a tag of the value matches a system language.</returns>
    internal static bool MatchesLanguage(string value, IReadOnlyList<string> systemLanguages)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(systemLanguages);
        ReadOnlySpan<char> rest = value;
        while (!rest.IsEmpty)
        {
            int comma = rest.IndexOf(',');
            ReadOnlySpan<char> tag = (comma < 0 ? rest : rest[..comma]).Trim(" \t\r\n\f");
            rest = comma < 0 ? default : rest[(comma + 1)..];
            if (tag.IsEmpty)
            {
                continue;
            }

            foreach (string language in systemLanguages)
            {
                if (LanguagesMatch(tag, language))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Equal ignoring case, or one is a prefix of the other followed by '-' (the range matching of RFC 4647 section 3.3.1 in both directions).
    private static bool LanguagesMatch(ReadOnlySpan<char> tag, ReadOnlySpan<char> language)
    {
        language = language.Trim(" \t\r\n\f");
        if (language.IsEmpty)
        {
            return false;
        }

        if (tag.Equals(language, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        ReadOnlySpan<char> shorter = tag.Length < language.Length ? tag : language;
        ReadOnlySpan<char> longer = tag.Length < language.Length ? language : tag;
        return longer.Length > shorter.Length && longer[shorter.Length] == '-' && longer[..shorter.Length].Equals(shorter, StringComparison.OrdinalIgnoreCase);
    }
}
