// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Formatting;

/// <summary>The intensity of a light per color channel (FR-FMT-186), relative to a light that shows a matte surface facing it in its own color.</summary>
/// <param name="Red">The red intensity. A negative intensity takes light away.</param>
/// <param name="Green">The green intensity.</param>
/// <param name="Blue">The blue intensity.</param>
/// <remarks>Maps to ST_LightRigType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public readonly record struct LightIntensity(double Red, double Green, double Blue);

/// <summary>
/// One directional light of a light rig (FR-FMT-186). The direction is a unit vector from the shape to the light for the rig direction
/// <see cref="LightRigDirection.Top"/>: x points right, y points down and z points at the viewer of the unrotated shape.
/// </summary>
/// <param name="X">The x component of the direction.</param>
/// <param name="Y">The y component of the direction.</param>
/// <param name="Z">The z component of the direction.</param>
/// <param name="Diffuse">The intensity the light adds to the diffuse shading; zero for a light that only makes highlights.</param>
/// <param name="Specular">The intensity of the highlight of the light; zero for a light that makes none.</param>
/// <remarks>Maps to ST_LightRigType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public readonly record struct RigLight(double X, double Y, double Z, LightIntensity Diffuse, LightIntensity Specular);

/// <summary>The shading definition of a light rig (FR-FMT-186). <see cref="MaterialPresets"/> describes how it is applied.</summary>
/// <remarks>Maps to ST_LightRigType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed class LightRigDefinition
{
    internal LightRigDefinition(double ambient, params RigLight[] lights)
    {
        Ambient = new LightIntensity(ambient, ambient, ambient);
        Lights = lights.AsReadOnly();
    }

    /// <summary>Gets the light that reaches every surface whatever its direction.</summary>
    /// <remarks>Part of the mapping of ST_LightRigType (ECMA-376 Part 1).</remarks>
    public LightIntensity Ambient { get; }

    /// <summary>Gets the directional lights; never empty.</summary>
    /// <remarks>Part of the mapping of ST_LightRigType (ECMA-376 Part 1).</remarks>
    public IReadOnlyList<RigLight> Lights { get; }
}

/// <summary>How the highlight of a material depends on the directions of the surface, the light and the viewer (FR-FMT-186).</summary>
/// <remarks>Maps to ST_PresetMaterialType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum SpecularModel
{
    /// <summary>The cosine between the mirrored light direction and the direction to the viewer.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    Reflection,

    /// <summary>The cosine between the surface normal and the direction halfway between the light and the viewer.</summary>
    /// <remarks>A value of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    HalfVector,
}

/// <summary>The shading definition of a material (FR-FMT-186). <see cref="MaterialPresets"/> describes how the values are applied.</summary>
/// <remarks>Maps to ST_PresetMaterialType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed class MaterialDefinition
{
    internal MaterialDefinition()
    {
    }

    /// <summary>Gets the share of the surface color that shows without any light.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double Emission { get; internal init; }

    /// <summary>Gets the response to the ambient light of the rig.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double Ambient { get; internal init; } = 1;

    /// <summary>Gets the response to the diffuse intensity of the lights.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double Diffuse { get; internal init; } = 1;

    /// <summary>Gets the share of white that is mixed into the surface color before it is lit, from 0 to 1.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double Whitening { get; internal init; }

    /// <summary>Gets the strength of the highlights in the color of the light.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double Specular { get; internal init; }

    /// <summary>Gets the strength of the highlights in the color of the surface; negative when light surfaces shine less.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double SpecularTint { get; internal init; }

    /// <summary>Gets the exponent that narrows the highlights; at least 1.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double SpecularExponent { get; internal init; } = 1;

    /// <summary>Gets how the highlights are computed.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public SpecularModel SpecularModel { get; internal init; }

    /// <summary>Gets how far a surface seen edge-on turns to <see cref="EdgeLevel"/>, from 0 to 1.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double EdgeStrength { get; internal init; }

    /// <summary>Gets the exponent that narrows the edge response; at least 1.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double EdgeExponent { get; internal init; } = 1;

    /// <summary>Gets the gray level of the edge response: 0 for black, 1 for white.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double EdgeLevel { get; internal init; }

    /// <summary>Gets the opacity of a surface that faces the viewer, from 0 to 1.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double FacingOpacity { get; internal init; } = 1;

    /// <summary>Gets the opacity of a surface seen edge-on, from 0 to 1.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double EdgeOpacity { get; internal init; } = 1;

    /// <summary>Gets the exponent of the change from <see cref="FacingOpacity"/> to <see cref="EdgeOpacity"/>; at least 1.</summary>
    /// <remarks>Part of the mapping of ST_PresetMaterialType (ECMA-376 Part 1).</remarks>
    public double OpacityExponent { get; internal init; } = 1;
}
