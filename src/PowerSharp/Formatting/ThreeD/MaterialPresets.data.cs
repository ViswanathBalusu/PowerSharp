// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formatting;

/// <summary>
/// The shading definitions of the 15 materials (FR-FMT-186): diffuse, specular and edge response, authored by the PowerSharp team
/// from measurements of renders of team-made decks.
/// </summary>
/// <remarks>
/// <para>
/// Color values are the encoded sRGB components from 0 to 1, not linear light. For a surface of color c with unit normal n, unit
/// direction v to the viewer and the lights of <see cref="LightRigPresets"/> with unit directions l:
/// </para>
/// <list type="number">
/// <item><description>Base: <c>b = c + (1 - c) * Whitening</c>.</description></item>
/// <item><description>Lit color: <c>b * (Emission + Ambient * rig ambient + Diffuse * sum of (light diffuse * max(0, n.l)))</c>.</description></item>
/// <item><description>Edge: with <c>e = min(1, EdgeStrength * (1 - n.v)^EdgeExponent)</c> the lit color becomes <c>lit * (1 - e) + EdgeLevel * e</c>.</description></item>
/// <item><description>Highlight: <c>(Specular + SpecularTint * c) * sum of (light specular * max(0, s)^SpecularExponent)</c>, not below 0, where s is
/// the cosine that <see cref="SpecularModel"/> names.</description></item>
/// <item><description>Opacity: <c>a = FacingOpacity + (EdgeOpacity - FacingOpacity) * (1 - n.v)^OpacityExponent</c>. The resulting color,
/// multiplied by the opacity, is <c>min(a, edge color * a + highlight)</c>.</description></item>
/// </list>
/// <para><see cref="PresetMaterial.Unknown"/> (a token that is not in the schema) resolves like <see cref="PresetMaterial.WarmMatte"/>, the schema default.</para>
/// </remarks>
public static class MaterialPresets
{
    // Method (T10.04.05). Hemispheres of every material, in up to four colors and under three rigs whose lights were known from the
    // matte material (LightRigPresets), were rendered by PowerPoint 16.0 build 20625 (32-bit, Office Home & Business 2019 retail).
    // The responses were fitted to the renders by least squares with the formula of the remarks. The formula itself was chosen because
    // it explains the renders; it is no documented model of PowerPoint. Responses are relative to matte, for which ambient and
    // diffuse are 1 by definition.
    //
    // The number behind each name is the root mean square residual of color values from 0 to 1 on balls with random colors, rigs,
    // directions and rotations (160 in all) that were not used in the fits of the materials, computed from these tables and those of
    // LightRigPresets.
    private static readonly MaterialDefinition[] s_definitions =
    [
        // LegacyMatte: 0.0032. Not distinguishable from matte.
        new(),

        // LegacyPlastic: 0.0061.
        new() { Specular = 0.973, SpecularExponent = 31.3, SpecularModel = SpecularModel.HalfVector },

        // LegacyMetal: 0.0044. The highlight has the color of the surface.
        new() { Ambient = 0.66, Diffuse = 0.665, SpecularTint = 0.976, SpecularExponent = 31.4, SpecularModel = SpecularModel.HalfVector },

        // LegacyWireframe. Estimated, not measured: PowerPoint draws the outlines of such a shape but no faces, so that there is no shading to fit.
        new() { FacingOpacity = 0, EdgeOpacity = 0 },

        // Matte: 0.0036.
        new(),

        // Plastic: 0.0052.
        new() { Specular = 0.576, SpecularExponent = 11.8 },

        // Metal: 0.0082. The peak of the highlight falls from 1.27 on black to about 1.05 on light colors; the tint approximates that.
        new() { Specular = 1.27, SpecularTint = -0.32, SpecularExponent = 11.7, EdgeStrength = 0.976, EdgeExponent = 4.05, EdgeLevel = 1 },

        // WarmMatte: 0.0038.
        new() { Specular = 0.291, SpecularExponent = 8 },

        // TranslucentPowder: 0.0039.
        new() { Specular = 0.297, SpecularExponent = 10, SpecularModel = SpecularModel.HalfVector, EdgeStrength = 0.96, EdgeExponent = 2, EdgeLevel = 1, FacingOpacity = 0.7, EdgeOpacity = 0 },

        // Powder: 0.0052.
        new() { Whitening = 0.5, Specular = 0.296, SpecularExponent = 10, SpecularModel = SpecularModel.HalfVector, EdgeStrength = 0.965, EdgeExponent = 2, EdgeLevel = 1 },

        // DarkEdge: 0.0088. Single pixels of narrow highlights next to the edge are off by up to 0.25.
        new() { Specular = 0.888, SpecularExponent = 31.6, EdgeStrength = 1, EdgeExponent = 2 },

        // SoftEdge: 0.0081. Surfaces seen nearly edge-on fade out (opacity 0.90 at a cosine of 0.2, 0.75 at 0.12), which the opacity approximates.
        new() { Specular = 0.888, SpecularExponent = 31.7, EdgeStrength = 0.89, EdgeExponent = 3.97, EdgeLevel = 1, EdgeOpacity = 0.18, OpacityExponent = 9.3 },

        // Clear: 0.0048. Nearly transparent where it faces the viewer.
        new() { Ambient = 0.98, Diffuse = 0.98, Specular = 0.562, SpecularExponent = 19.3, EdgeStrength = 0.63, EdgeExponent = 6.9, FacingOpacity = 0.095 },

        // Flat: 0.0071. Shows its color whatever the light; only its highlights and its edge depend on directions.
        new() { Emission = 1, Ambient = 0, Diffuse = 0, Specular = 0.68, SpecularExponent = 43, EdgeStrength = 0.87, EdgeExponent = 3.65 },

        // SoftMetal: 0.0058.
        new() { Specular = 0.482, SpecularTint = 0.498, SpecularExponent = 7.95 },
    ];

    /// <summary>Gets the number of materials in the table, 15; <see cref="PresetMaterial.Unknown"/> is not one of them.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public static int Count => s_definitions.Length;

    /// <summary>Gets the definition of a material.</summary>
    /// <param name="material">The material.</param>
    /// <returns>The definition; that of <see cref="PresetMaterial.WarmMatte"/> for <see cref="PresetMaterial.Unknown"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="material"/> is not a defined member of <see cref="PresetMaterial"/>.</exception>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public static MaterialDefinition Get(PresetMaterial material)
    {
        LineValidation.RequireDefined(material, nameof(material));
        return s_definitions[(int)(material == PresetMaterial.Unknown ? PresetMaterial.WarmMatte : material)];
    }
}
