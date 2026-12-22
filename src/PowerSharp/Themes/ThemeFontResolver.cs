// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.RichText;

namespace PowerSharp.Themes;

/// <content>Theme font references (spec 08 section 6.5, FR-THM-043, FR-THM-044, FR-THM-146).</content>
public sealed partial class EffectiveTheme
{
    /// <summary>Gets the typeface that a theme font reference such as <c>+mj-lt</c> stands for on the page of this theme.</summary>
    /// <param name="reference">The reference.</param>
    /// <param name="script">The ISO 15924 code of the script of the text, or <see langword="null"/>.</param>
    /// <returns>
    /// The Latin, East Asian or complex-script typeface of the major or minor collection; when an East Asian or complex-script one is
    /// empty, the script font of the collection for <paramref name="script"/>; <see langword="null"/> when there is none. A missing Latin
    /// typeface resolves to the one of the default theme and reports <c>PS0805</c>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="reference"/> is not a member of <see cref="ThemeFontRef"/>.</exception>
    public string? ResolveTypeface(ThemeFontRef reference, string? script)
    {
        ModelProperty.ThrowIfUndefined(reference, nameof(reference));
        bool major = reference is ThemeFontRef.MajorLatin or ThemeFontRef.MajorEastAsian or ThemeFontRef.MajorComplexScript;
        ThemeFontCollection collection = major ? _fonts.Major : _fonts.Minor;
        if (reference is ThemeFontRef.MajorLatin or ThemeFontRef.MinorLatin)
        {
            if (!collection.Latin.IsEmpty)
            {
                return collection.Latin.Typeface;
            }

            Reporter?.Report(
                DiagnosticDescriptors.FontSchemeIncomplete,
                deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"PS0805 {(major ? "major" : "minor")}"));
            return ThemeRepairs.GetLatinFont(major).Typeface;
        }

        ThemeFont font = reference is ThemeFontRef.MajorEastAsian or ThemeFontRef.MinorEastAsian ? collection.EastAsian : collection.ComplexScript;
        if (!font.IsEmpty)
        {
            return font.Typeface;
        }

        string? typeface = script is null ? null : collection.GetScriptFont(script);
        return string.IsNullOrEmpty(typeface) ? null : typeface;
    }
}
