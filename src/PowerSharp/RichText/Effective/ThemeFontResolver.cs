// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Themes;

namespace PowerSharp.RichText;

/// <summary>The typeface of a font slot after inheritance and theme resolution (spec 11 section 6.1.2, FR-TXT-138).</summary>
/// <param name="Typeface">The typeface to use; empty when the theme names none for the slot, which leaves the choice to the script of the text.</param>
/// <param name="Declared">The font as the level that supplies it declares it, with a theme reference such as <c>+mn-lt</c> unresolved.</param>
/// <param name="ThemeReference">The theme reference of <paramref name="Declared"/>, or <see langword="null"/> when it names a typeface.</param>
/// <param name="Source">The level that supplies <paramref name="Declared"/>.</param>
public sealed record ResolvedTextFont(string Typeface, TextFont Declared, ThemeFontRef? ThemeReference, SourceLevel Source);

/// <summary>Resolves theme typeface references (spec 11 section 6.1.1 level 10).</summary>
internal static class TextFontResolver
{
    /// <summary>Resolves a font against the theme of its page; without a theme, a reference resolves to the empty typeface.</summary>
    internal static ResolvedTextFont Resolve(TextFont font, SourceLevel source, EffectiveTheme? theme)
    {
        ThemeFontRef? reference = font.ThemeReference;
        string typeface = reference is { } known ? theme?.ResolveTypeface(known, script: null) ?? string.Empty : font.Typeface;
        return new ResolvedTextFont(typeface, font, reference, source);
    }
}
