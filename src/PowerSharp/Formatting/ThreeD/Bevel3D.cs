// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// One bevel of a 3D shape (<c>a:bevelT</c> or <c>a:bevelB</c>, <c>CT_Bevel</c>, FR-FMT-184, SR-FMT-104): a width, a height and
/// a preset profile.
/// </summary>
/// <remarks>
/// <para>
/// Every member is kept as declared: a <see langword="null"/> <see cref="Width"/> or <see cref="Height"/> means the file has no
/// <c>w</c> or <c>h</c> attribute (the schema default of 76,200 EMU, 6 points, applies), and a <see langword="null"/>
/// <see cref="Preset"/> means the file has no <c>prst</c> attribute (the schema default <see cref="BevelPreset.Circle"/> applies).
/// </para>
/// <para>
/// <see cref="BevelPreset.Unknown"/> means the file has a <c>prst</c> token that is not in the schema; then
/// <see cref="RawPresetToken"/> holds that token so that it is written back. For a known preset, and when the preset is absent,
/// <see cref="RawPresetToken"/> is <see langword="null"/>. The schema range (<c>ST_PositiveCoordinate</c>, 0 up to
/// 27,273,042,316,900 EMU) is not checked here: a reader clamps declared values and reports them, and the record keeps what it is
/// given. Two bevels are equal when all four members are equal.
/// </para>
/// </remarks>
/// <param name="Width">The declared width (<c>w</c>), or <see langword="null"/> when absent.</param>
/// <param name="Height">The declared height (<c>h</c>), or <see langword="null"/> when absent.</param>
/// <param name="Preset">The declared preset (<c>prst</c>), <see cref="BevelPreset.Unknown"/> for a token that is not in the schema, or <see langword="null"/> when absent.</param>
/// <param name="RawPresetToken">The token of an unrecognized preset, kept for write-back; <see langword="null"/> when the preset is known or absent.</param>
public sealed record Bevel3D(Length? Width, Length? Height, BevelPreset? Preset, string? RawPresetToken = null);

/// <summary>The 12 bevel presets of <c>ST_BevelPresetType</c> (FR-FMT-184) plus <see cref="Unknown"/>, in schema order.</summary>
public enum BevelPreset
{
    /// <summary>Token <c>relaxedInset</c>.</summary>
    RelaxedInset,

    /// <summary>Token <c>circle</c>; the schema default of <c>a:bevelT@prst</c> and <c>a:bevelB@prst</c>.</summary>
    Circle,

    /// <summary>Token <c>slope</c>.</summary>
    Slope,

    /// <summary>Token <c>cross</c>.</summary>
    Cross,

    /// <summary>Token <c>angle</c>.</summary>
    Angle,

    /// <summary>Token <c>softRound</c>.</summary>
    SoftRound,

    /// <summary>Token <c>convex</c>.</summary>
    Convex,

    /// <summary>Token <c>coolSlant</c>.</summary>
    CoolSlant,

    /// <summary>Token <c>divot</c>.</summary>
    Divot,

    /// <summary>Token <c>riblet</c>.</summary>
    Riblet,

    /// <summary>Token <c>hardEdge</c>.</summary>
    HardEdge,

    /// <summary>Token <c>artDeco</c>.</summary>
    ArtDeco,

    /// <summary>A token that is not an <c>ST_BevelPresetType</c> value; it has no schema token of its own.</summary>
    Unknown,
}

/// <summary>
/// The exact, case-sensitive schema tokens of <see cref="BevelPreset"/> (<c>ST_BevelPresetType</c>) and the lookups between members and tokens.
/// </summary>
/// <remarks>
/// The table is built once and never changes. A token that is not in the schema, including one that differs only in case, maps to
/// <see cref="BevelPreset.Unknown"/>; the caller keeps the raw token for write-back.
/// </remarks>
public static class BevelPresetTokens
{
    // Tokens in the member order of BevelPreset; the position in the array is the numeric value of the member.
    private static readonly string[] s_tokens =
    [
        "relaxedInset",
        "circle",
        "slope",
        "cross",
        "angle",
        "softRound",
        "convex",
        "coolSlant",
        "divot",
        "riblet",
        "hardEdge",
        "artDeco",
    ];

    private static readonly TokenTable s_table = new(s_tokens);

    /// <summary>Gets the number of <c>ST_BevelPresetType</c> tokens, which is the number of <see cref="BevelPreset"/> members except <see cref="BevelPreset.Unknown"/> (12).</summary>
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a bevel preset.</summary>
    /// <param name="value">The bevel preset.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="BevelPreset.Unknown"/> or not a defined member.</exception>
    public static string GetToken(BevelPreset value)
    {
        if ((uint)value >= (uint)s_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The bevel preset has no schema token.");
        }

        return s_tokens[(int)value];
    }

    /// <summary>Finds the bevel preset of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:bevelT@prst</c>.</param>
    /// <returns>The member, or <see cref="BevelPreset.Unknown"/> when <paramref name="token"/> is not an <c>ST_BevelPresetType</c> token.</returns>
    public static BevelPreset GetBevelPreset(ReadOnlySpan<char> token)
    {
        int index = s_table.Find(token);
        return index < 0 ? BevelPreset.Unknown : (BevelPreset)index;
    }

    /// <summary>Finds the bevel preset of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="BevelPreset.Unknown"/> when the bytes are not an <c>ST_BevelPresetType</c> token.</returns>
    public static BevelPreset GetBevelPreset(ReadOnlySpan<byte> utf8Token)
    {
        int index = s_table.Find(utf8Token);
        return index < 0 ? BevelPreset.Unknown : (BevelPreset)index;
    }
}
