// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// The 3D format of a shape (<c>a:sp3d</c>, <c>CT_Shape3D</c>, FR-FMT-184, SR-FMT-104): the z offset, the extrusion height, the
/// contour width, the material, the top and bottom bevels and the extrusion and contour colors.
/// </summary>
/// <remarks>
/// <para>
/// Every member is kept as declared. A <see langword="null"/> <see cref="Z"/>, <see cref="ExtrusionHeight"/> or
/// <see cref="ContourWidth"/> means the file has no <c>z</c>, <c>extrusionH</c> or <c>contourW</c> attribute (the schema default
/// of 0 applies), a <see langword="null"/> <see cref="Material"/> means the file has no <c>prstMaterial</c> attribute (the schema
/// default <see cref="PresetMaterial.WarmMatte"/> applies), a <see langword="null"/> <see cref="Top"/> or <see cref="Bottom"/>
/// means the file has no <c>a:bevelT</c> or <c>a:bevelB</c> child (no bevel on that side), and a <see langword="null"/>
/// <see cref="ExtrusionColor"/> or <see cref="ContourColor"/> means the file has no <c>a:extrusionClr</c> or <c>a:contourClr</c>
/// child.
/// </para>
/// <para>
/// <see cref="PresetMaterial.Unknown"/> means the file has a <c>prstMaterial</c> token that is not in the schema; then
/// <see cref="RawMaterialToken"/> holds that token so that it is written back. For a known material, and when the material is
/// absent, <see cref="RawMaterialToken"/> is <see langword="null"/>. The schema ranges (<c>ST_PositiveCoordinate</c> for the
/// extrusion height and the contour width) are not checked here: a reader clamps declared values and reports them, and the record
/// keeps what it is given. Two shapes are equal when all nine members are equal; the colors compare by
/// <see cref="ColorSpec.Equals(ColorSpec?)"/>.
/// </para>
/// </remarks>
/// <param name="Z">The declared z offset (<c>z</c>, <c>ST_Coordinate</c>), or <see langword="null"/> when absent.</param>
/// <param name="ExtrusionHeight">The declared extrusion height (<c>extrusionH</c>), or <see langword="null"/> when absent.</param>
/// <param name="ContourWidth">The declared contour width (<c>contourW</c>), or <see langword="null"/> when absent.</param>
/// <param name="Material">The declared material (<c>prstMaterial</c>), <see cref="PresetMaterial.Unknown"/> for a token that is not in the schema, or <see langword="null"/> when absent.</param>
/// <param name="Top">The top bevel (<c>a:bevelT</c>), or <see langword="null"/> when absent.</param>
/// <param name="Bottom">The bottom bevel (<c>a:bevelB</c>), or <see langword="null"/> when absent.</param>
/// <param name="ExtrusionColor">The extrusion color (<c>a:extrusionClr</c>), or <see langword="null"/> when absent.</param>
/// <param name="ContourColor">The contour color (<c>a:contourClr</c>), or <see langword="null"/> when absent.</param>
/// <param name="RawMaterialToken">The token of an unrecognized material, kept for write-back; <see langword="null"/> when the material is known or absent.</param>
public sealed record Shape3D(
    Length? Z,
    Length? ExtrusionHeight,
    Length? ContourWidth,
    PresetMaterial? Material,
    Bevel3D? Top,
    Bevel3D? Bottom,
    ColorSpec? ExtrusionColor,
    ColorSpec? ContourColor,
    string? RawMaterialToken = null);

/// <summary>The 15 materials of <c>ST_PresetMaterialType</c> (FR-FMT-184) plus <see cref="Unknown"/>, in schema order.</summary>
/// <remarks>Maps to ST_PresetMaterialType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum PresetMaterial
{
    /// <summary>Token <c>legacyMatte</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    LegacyMatte,

    /// <summary>Token <c>legacyPlastic</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    LegacyPlastic,

    /// <summary>Token <c>legacyMetal</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    LegacyMetal,

    /// <summary>Token <c>legacyWireframe</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    LegacyWireframe,

    /// <summary>Token <c>matte</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    Matte,

    /// <summary>Token <c>plastic</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    Plastic,

    /// <summary>Token <c>metal</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    Metal,

    /// <summary>Token <c>warmMatte</c>; the schema default of <c>a:sp3d@prstMaterial</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    WarmMatte,

    /// <summary>Token <c>translucentPowder</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    TranslucentPowder,

    /// <summary>Token <c>powder</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    Powder,

    /// <summary>Token <c>dkEdge</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    DarkEdge,

    /// <summary>Token <c>softEdge</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    SoftEdge,

    /// <summary>Token <c>clear</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    Clear,

    /// <summary>Token <c>flat</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    Flat,

    /// <summary>Token <c>softmetal</c>.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    SoftMetal,

    /// <summary>A token that is not an <c>ST_PresetMaterialType</c> value; it has no schema token of its own.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    Unknown,
}

/// <summary>
/// The exact, case-sensitive schema tokens of <see cref="PresetMaterial"/> (<c>ST_PresetMaterialType</c>) and the lookups between members and tokens.
/// </summary>
/// <remarks>
/// The table is built once and never changes. A token that is not in the schema, including one that differs only in case, maps to
/// <see cref="PresetMaterial.Unknown"/>; the caller keeps the raw token for write-back.
/// </remarks>
public static class PresetMaterialTokens
{
    // Tokens in the member order of PresetMaterial; the position in the array is the numeric value of the member.
    private static readonly string[] s_tokens =
    [
        "legacyMatte",
        "legacyPlastic",
        "legacyMetal",
        "legacyWireframe",
        "matte",
        "plastic",
        "metal",
        "warmMatte",
        "translucentPowder",
        "powder",
        "dkEdge",
        "softEdge",
        "clear",
        "flat",
        "softmetal",
    ];

    private static readonly TokenTable s_table = new(s_tokens);

    /// <summary>Gets the number of <c>ST_PresetMaterialType</c> tokens, which is the number of <see cref="PresetMaterial"/> members except <see cref="PresetMaterial.Unknown"/> (15).</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a material.</summary>
    /// <param name="value">The material.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="PresetMaterial.Unknown"/> or not a defined member.</exception>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public static string GetToken(PresetMaterial value)
    {
        if ((uint)value >= (uint)s_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The material has no schema token.");
        }

        return s_tokens[(int)value];
    }

    /// <summary>Finds the material of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:sp3d@prstMaterial</c>.</param>
    /// <returns>The member, or <see cref="PresetMaterial.Unknown"/> when <paramref name="token"/> is not an <c>ST_PresetMaterialType</c> token.</returns>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public static PresetMaterial GetPresetMaterial(ReadOnlySpan<char> token)
    {
        int index = s_table.Find(token);
        return index < 0 ? PresetMaterial.Unknown : (PresetMaterial)index;
    }

    /// <summary>Finds the material of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="PresetMaterial.Unknown"/> when the bytes are not an <c>ST_PresetMaterialType</c> token.</returns>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public static PresetMaterial GetPresetMaterial(ReadOnlySpan<byte> utf8Token)
    {
        int index = s_table.Find(utf8Token);
        return index < 0 ? PresetMaterial.Unknown : (PresetMaterial)index;
    }
}
