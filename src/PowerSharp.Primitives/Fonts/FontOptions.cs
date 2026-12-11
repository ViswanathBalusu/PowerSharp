// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Primitives.Fonts;

/// <summary>
/// The font settings that travel through the options of an operation: the font sources, the caller's substitution and fallback
/// rules, the built-in tables to use and the default fonts of the slots (spec 12 section 3.3, FR-LYT-401). <c>LoadOptions.Fonts</c>,
/// the save, render and export options compose it (spec 07 section 3.4).
/// </summary>
/// <remarks>
/// <para>
/// The record is plain data in <c>PowerSharp.Primitives</c> (IR-LYT-005): it parses no font and reads no file. The font provider of
/// <c>PowerSharp.Text</c> is built from it; no font setting is global mutable state.
/// </para>
/// <para>
/// The record is immutable and validated on construction: every property checks its value when it is set, including in a
/// <c>with</c> expression, and the list properties hold immutable copies of the lists that were assigned. Only the order of the code
/// points of a <see cref="FontFallbackRule"/> that a <c>with</c> expression changed is left to <see cref="Validate"/>. Two records
/// are equal when their settings are equal, comparing the lists element by element.
/// </para>
/// </remarks>
public sealed record FontOptions
{
    private const string DefaultRegularFontName = "Calibri";

    private const string DefaultEastAsianFontName = "Yu Gothic";

    private const string DefaultSymbolFontName = "Segoe UI Symbol";

    private const string DefaultHanScriptCode = "Hans";

    /// <summary>
    /// Gets the options with every member at its default: system and document fonts, no rules, the built-in tables, Calibri,
    /// Yu Gothic and Segoe UI Symbol as the default fonts and <c>Hans</c> as the default Han script.
    /// </summary>
    public static FontOptions Default { get; } = new();

    /// <summary>Gets where fonts come from. The default is <c>new FontSources()</c>. It must not be <see langword="null"/>.</summary>
    public FontSources Sources
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Sources));
            field = value;
        }
    } = new();

    /// <summary>
    /// Gets the caller's substitution rules, applied in order before the built-in table (FR-LYT-065). The default is empty. No entry
    /// may be <see langword="null"/>.
    /// </summary>
    public IReadOnlyList<FontSubstitutionRule> SubstitutionRules
    {
        get;
        init => field = FontValidation.CopyRules(value, nameof(SubstitutionRules));
    } = FontValidation.CopyRules<FontSubstitutionRule>([], nameof(SubstitutionRules));

    /// <summary>
    /// Gets the caller's fallback rules, applied in order before the built-in script chains (FR-LYT-067). The default is empty. No
    /// entry may be <see langword="null"/>.
    /// </summary>
    public IReadOnlyList<FontFallbackRule> FallbackRules
    {
        get;
        init => field = FontValidation.CopyRules(value, nameof(FallbackRules));
    } = FontValidation.CopyRules<FontFallbackRule>([], nameof(FallbackRules));

    /// <summary>
    /// Gets a value that tells whether the built-in substitution table (spec 12 section 6.6) applies after the caller's rules. The
    /// default is <see langword="true"/>.
    /// </summary>
    public bool UseBuiltInSubstitutions { get; init; } = true;

    /// <summary>
    /// Gets a value that tells whether the built-in script fallback chains (spec 12 section 6.7) apply after the caller's rules. The
    /// default is <see langword="true"/>.
    /// </summary>
    public bool UseBuiltInFallbacks { get; init; } = true;

    /// <summary>
    /// Gets the family used for the Latin and complex-script slots when a run has no typeface and when every substitution fails
    /// (FR-LYT-066). The default is Calibri. It must not be empty or white space.
    /// </summary>
    public string DefaultRegularFont
    {
        get;
        init => field = FontValidation.RequireFamily(value, nameof(DefaultRegularFont));
    } = DefaultRegularFontName;

    /// <summary>
    /// Gets the family used for the East Asian slot when a run has no typeface and when every substitution fails (FR-LYT-066). The
    /// default is Yu Gothic. It must not be empty or white space.
    /// </summary>
    public string DefaultEastAsianFont
    {
        get;
        init => field = FontValidation.RequireFamily(value, nameof(DefaultEastAsianFont));
    } = DefaultEastAsianFontName;

    /// <summary>
    /// Gets the family used for the symbol slot when a run has no typeface and when every substitution fails (FR-LYT-066). The
    /// default is Segoe UI Symbol. It must not be empty or white space.
    /// </summary>
    public string DefaultSymbolFont
    {
        get;
        init => field = FontValidation.RequireFamily(value, nameof(DefaultSymbolFont));
    } = DefaultSymbolFontName;

    /// <summary>
    /// Gets the ISO 15924 script that Han characters take in the East Asian slot when the run has no CJK language (spec 12 section
    /// 6.4.3), such as <c>Hans</c> (the default) or <c>Hant</c>. It must be four ASCII letters.
    /// </summary>
    public string DefaultHanScript
    {
        get;
        init => field = FontValidation.RequireScriptCode(value, nameof(DefaultHanScript));
    } = DefaultHanScriptCode;

    /// <summary>
    /// Gets the families tried for the math font of a run whose typeface has no <c>MATH</c> table (spec 19 FR-MTH-181). The default
    /// is empty, which selects the built-in list. Entries must not be empty or white space.
    /// </summary>
    public IReadOnlyList<string> MathFallbackFonts
    {
        get;
        init => field = FontValidation.CopyFamilies(value, nameof(MathFallbackFonts));
    } = FontValidation.EmptyStrings;

    /// <summary>Checks the whole record, including the parts that a <c>with</c> expression cannot check one property at a time.</summary>
    /// <exception cref="ArgumentException">
    /// A <see cref="FallbackRules"/> entry has a last code point below its first; <see cref="ArgumentException.ParamName"/> is
    /// <c>FallbackRules</c>.
    /// </exception>
    public void Validate()
    {
        foreach (FontFallbackRule rule in FallbackRules)
        {
            try
            {
                rule.Validate();
            }
            catch (ArgumentException exception)
            {
                throw new ArgumentException(exception.Message, nameof(FallbackRules), exception);
            }
        }
    }

    /// <inheritdoc/>
    public bool Equals(FontOptions? other)
    {
        return other is not null
            && UseBuiltInSubstitutions == other.UseBuiltInSubstitutions
            && UseBuiltInFallbacks == other.UseBuiltInFallbacks
            && string.Equals(DefaultRegularFont, other.DefaultRegularFont, StringComparison.Ordinal)
            && string.Equals(DefaultEastAsianFont, other.DefaultEastAsianFont, StringComparison.Ordinal)
            && string.Equals(DefaultSymbolFont, other.DefaultSymbolFont, StringComparison.Ordinal)
            && string.Equals(DefaultHanScript, other.DefaultHanScript, StringComparison.Ordinal)
            && Sources.Equals(other.Sources)
            && FontValidation.ListEquals(SubstitutionRules, other.SubstitutionRules)
            && FontValidation.ListEquals(FallbackRules, other.FallbackRules)
            && FontValidation.ListEquals(MathFallbackFonts, other.MathFallbackFonts);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(UseBuiltInSubstitutions);
        hash.Add(UseBuiltInFallbacks);
        hash.Add(DefaultRegularFont, StringComparer.Ordinal);
        hash.Add(DefaultEastAsianFont, StringComparer.Ordinal);
        hash.Add(DefaultSymbolFont, StringComparer.Ordinal);
        hash.Add(DefaultHanScript, StringComparer.Ordinal);
        hash.Add(Sources);
        FontValidation.AddList(ref hash, SubstitutionRules);
        FontValidation.AddList(ref hash, FallbackRules);
        FontValidation.AddList(ref hash, MathFallbackFonts);
        return hash.ToHashCode();
    }
}
