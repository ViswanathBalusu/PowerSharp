// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Themes;

/// <summary>
/// One font of a theme font collection (<c>a:latin</c>, <c>a:ea</c> or <c>a:cs</c>, <c>CT_TextFont</c>; spec 08 section 3.3,
/// FR-THM-041): a typeface and the optional hints that go with it, kept exactly as written.
/// </summary>
/// <remarks>
/// <para>
/// The typeface may be empty: an empty East Asian or complex-script typeface means that the script font of the collection for the
/// language of the text decides (spec 08 section 6.5). A typeface that is <see langword="null"/>, which only
/// <see langword="default"/>(<see cref="ThemeFont"/>) has, is stored as empty by <see cref="ThemeFontCollection"/>.
/// </para>
/// <para>
/// <paramref name="Panose"/> is the ten PANOSE classification bytes as twenty hexadecimal digits, and is kept as the file wrote it
/// (case and length included, also when it is not well formed). <paramref name="PitchFamily"/> and <paramref name="Charset"/> are the
/// Windows <c>pitchFamily</c> and <c>charset</c> bytes. The schema type of both attributes is the signed <c>xsd:byte</c>; a value is
/// held here as the unsigned byte with the same bits, so that the charset <c>-122</c> of a file is 134 (<c>GB2312_CHARSET</c>) here.
/// </para>
/// </remarks>
/// <param name="Typeface">The typeface name; empty when the slot declares none.</param>
/// <param name="Panose">The PANOSE hex string as written, or <see langword="null"/> when the attribute is absent.</param>
/// <param name="PitchFamily">The pitch and family byte, or <see langword="null"/> when the attribute is absent.</param>
/// <param name="Charset">The character set byte, or <see langword="null"/> when the attribute is absent.</param>
public readonly record struct ThemeFont(string Typeface, string? Panose = null, byte? PitchFamily = null, byte? Charset = null)
{
    /// <summary>Gets a font with an empty typeface and no hints.</summary>
    public static ThemeFont Empty => new(string.Empty);

    /// <summary>Gets a value indicating whether the typeface is empty (or <see langword="null"/>).</summary>
    public bool IsEmpty => string.IsNullOrEmpty(Typeface);
}
