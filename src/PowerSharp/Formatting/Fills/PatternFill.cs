// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// A pattern fill (<c>a:pattFill</c>, FR-FMT-040): a preset 8 by 8 cell pattern painted in a foreground and a background color.
/// </summary>
/// <remarks>
/// <para>
/// Every member is kept as declared. A <see langword="null"/> <see cref="Pattern"/> means the file has no <c>prst</c>
/// attribute; <see cref="PresetPattern.Unknown"/> means the file has a token that is not in the schema, and then
/// <see cref="RawToken"/> holds that token so that it is written back (FR-FMT-044). For a known preset <see cref="RawToken"/>
/// is <see langword="null"/>. A <see langword="null"/> color means the file declares none; the missing foreground resolves to
/// black and the missing background to white (FR-FMT-042).
/// </para>
/// <para>
/// The <see cref="Pattern"/> property hides the static <see cref="Fill.Pattern(PresetPattern, ColorSpec, ColorSpec)"/> helper
/// of the base record for instance access; call the helper as <c>Fill.Pattern(...)</c>. Two pattern fills are equal when all four
/// members are equal.
/// </para>
/// </remarks>
public sealed record PatternFill : Fill
{
    /// <summary>Initializes a pattern fill.</summary>
    /// <param name="pattern">The preset, or <see langword="null"/> when the file has no <c>prst</c> attribute.</param>
    /// <param name="foreground">The declared foreground color (<c>a:fgClr</c>), or <see langword="null"/> when absent.</param>
    /// <param name="background">The declared background color (<c>a:bgClr</c>), or <see langword="null"/> when absent.</param>
    /// <param name="rawToken">The token of an unrecognized preset, kept for write-back; <see langword="null"/> otherwise.</param>
    public PatternFill(PresetPattern? pattern, ColorSpec? foreground, ColorSpec? background, string? rawToken = null)
    {
        Pattern = pattern;
        Foreground = foreground;
        Background = background;
        RawToken = rawToken;
    }

    /// <summary>Gets the preset, or <see langword="null"/> when the file has no <c>prst</c> attribute; <see cref="PresetPattern.Unknown"/> for a token that is not in the schema.</summary>
    public new PresetPattern? Pattern { get; init; }

    /// <summary>Gets the declared foreground color (<c>a:fgClr</c>), or <see langword="null"/> when absent.</summary>
    public ColorSpec? Foreground { get; init; }

    /// <summary>Gets the declared background color (<c>a:bgClr</c>), or <see langword="null"/> when absent.</summary>
    public ColorSpec? Background { get; init; }

    /// <summary>Gets the token of an unrecognized preset, kept for write-back, or <see langword="null"/> when the preset is known or absent.</summary>
    public string? RawToken { get; init; }

    /// <summary>Deconstructs the fill into its members.</summary>
    /// <param name="pattern">The preset.</param>
    /// <param name="foreground">The foreground color.</param>
    /// <param name="background">The background color.</param>
    /// <param name="rawToken">The raw token of an unrecognized preset.</param>
    public void Deconstruct(out PresetPattern? pattern, out ColorSpec? foreground, out ColorSpec? background, out string? rawToken)
    {
        pattern = Pattern;
        foreground = Foreground;
        background = Background;
        rawToken = RawToken;
    }
}
