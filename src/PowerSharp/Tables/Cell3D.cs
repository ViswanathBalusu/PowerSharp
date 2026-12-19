// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Tables;

/// <summary>
/// The 3D format of a table cell (<c>a:cell3D</c>, <c>CT_Cell3D</c> of ECMA-376 Part 1 §21.1.3.4; spec 13 section 3.3, FR-TBL-046, SR-TBL-022): a bevel, a light
/// rig and a material, reusing the records of spec 10 (IR-TBL-004).
/// </summary>
/// <remarks>
/// <para>
/// Every member is kept as declared, like <see cref="Shape3D"/>: a <see langword="null"/> <see cref="Bevel"/> or <see cref="LightRig"/> means the file has no
/// <c>a:bevel</c> or <c>a:lightRig</c> child, and a <see langword="null"/> <see cref="Material"/> means the file has no <c>prstMaterial</c> attribute. In that
/// case the effective material is <see cref="CellFormat.DefaultMaterial"/>; the defaults inside a declared bevel are those of <see cref="Bevel3D"/>, and the
/// light rig has no default (its <c>rig</c> and <c>dir</c> are required by the schema).
/// </para>
/// <para>
/// <see cref="PresetMaterial.Unknown"/> means the file has a <c>prstMaterial</c> token that is not in the schema; then <see cref="RawMaterialToken"/> holds
/// that token so that it is written back. The record has value equality, so one instance can be shared by cells and table styles. The extension list
/// (<c>a:extLst</c>) of the element has no member of its own; see the remarks of <see cref="CellFormat"/>.
/// </para>
/// </remarks>
/// <param name="Bevel">The bevel (<c>a:bevel</c>), or <see langword="null"/> when absent.</param>
/// <param name="LightRig">The light rig (<c>a:lightRig</c>), or <see langword="null"/> when absent.</param>
/// <param name="Material">The declared material (<c>prstMaterial</c>), <see cref="PresetMaterial.Unknown"/> for a token that is not in the schema, or <see langword="null"/> when absent.</param>
/// <param name="RawMaterialToken">The token of an unrecognized material, kept for write-back; <see langword="null"/> when the material is known or absent.</param>
public sealed record Cell3D(Bevel3D? Bevel, LightRig3D? LightRig, PresetMaterial? Material, string? RawMaterialToken = null);
