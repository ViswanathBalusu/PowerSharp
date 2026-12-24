// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The light on surfaces of one material under one light rig (RR-FMT-038): the formula of <see cref="MaterialPresets"/> with the values of that table
/// and of <see cref="LightRigPresets"/>, written as a factor and a summand for any surface color.
/// </summary>
internal sealed class MaterialShading
{
    private readonly MaterialDefinition _material;
    private readonly float _alpha;
    private readonly Vector3 _ambient;
    private readonly List<(double X, double Y, double Z, double HalfwayLength, Vector3 Diffuse, Vector3 Specular)> _lights = [];

    /// <summary>Prepares the light.</summary>
    /// <param name="material">The material.</param>
    /// <param name="rig">The light rig.</param>
    /// <param name="alpha">The opacity of the colors that are lit; highlights keep their strength on translucent ones.</param>
    /// <param name="turn">How far the shape is turned clockwise under the lights in radians; 0 when the lights turn with it.</param>
    internal MaterialShading(PresetMaterial material, LightRig3D rig, float alpha = 1, double turn = 0)
    {
        _alpha = alpha;
        _material = MaterialPresets.Get(material);
        LightRigDefinition definition = LightRigPresets.Get(rig.Rig);
        _ambient = ToVector(definition.Ambient);
        foreach (RigLight light in definition.Lights)
        {
            (double x, double y, double z) = rig.Rotation is { } rotation
                ? TurnBack(rotation, light.X, light.Y, light.Z)
                : TurnClockwise(LightRigPresets.GetDirectionAngle(rig.Direction).Radians, light.X, light.Y, light.Z);
            (x, y, z) = turn == 0 ? (x, y, z) : TurnClockwise(-turn, x, y, z);
            _lights.Add((x, y, z, Math.Sqrt((x * x) + (y * y) + ((z + 1) * (z + 1))), ToVector(light.Diffuse), ToVector(light.Specular)));
        }

        Facing = Shade(0, 0, 1);
    }

    /// <summary>Gets a value indicating whether the opacity depends on the direction of a surface.</summary>
    internal bool HasOpacityOfSides => _material.EdgeOpacity != _material.FacingOpacity;

    /// <summary>Gets the light on the front of the shape.</summary>
    internal SurfaceLight Facing { get; }

    /// <summary>Gets the light on a surface.</summary>
    /// <param name="x">The x coordinate of the unit normal, to the right.</param>
    /// <param name="y">Its y coordinate, down.</param>
    /// <param name="z">Its z coordinate, to the viewer.</param>
    internal SurfaceLight Shade(double x, double y, double z)
    {
        Vector3 lit = _ambient * (float)_material.Ambient;
        Vector3 shine = default;
        foreach ((double lightX, double lightY, double lightZ, double halfwayLength, Vector3 diffuse, Vector3 specular) in _lights)
        {
            double cosine = (x * lightX) + (y * lightY) + (z * lightZ);
            lit += diffuse * (float)(_material.Diffuse * Math.Max(0, cosine));
            double highlight = _material.SpecularModel == SpecularModel.Reflection ? (2 * cosine * z) - lightZ : GetHalfwayCosine(x, y, z, lightX, lightY, lightZ, halfwayLength);
            if (highlight > 0)
            {
                shine += specular * (float)Pow(highlight, _material.SpecularExponent);
            }
        }

        // Lit color and highlight, both linear in the color c of the surface: c * factor + summand.
        lit += new Vector3((float)_material.Emission);
        Vector3 factor = lit * (float)(1 - _material.Whitening);
        Vector3 summand = lit * (float)_material.Whitening;
        double side = Math.Max(0, 1 - z);
        float edge = _material.EdgeStrength == 0 ? 0 : (float)Math.Min(1, _material.EdgeStrength * Pow(side, _material.EdgeExponent));
        factor *= 1 - edge;
        summand = (summand * (1 - edge)) + new Vector3((float)_material.EdgeLevel * edge);

        // The highlight does not become transparent with the surface, and the opacity is applied to the sum.
        double sides = HasOpacityOfSides ? (_material.EdgeOpacity - _material.FacingOpacity) * Pow(side, _material.OpacityExponent) : 0;
        float opacity = _alpha * (float)Math.Clamp(_material.FacingOpacity + sides, 0, 1);
        shine /= Math.Max(opacity, 1f / 255);
        factor += shine * (float)_material.SpecularTint;
        summand += shine * (float)_material.Specular;
        return new SurfaceLight(factor, Vector3.Clamp(summand, Vector3.Zero, Vector3.One), opacity);
    }

    private static double GetHalfwayCosine(double x, double y, double z, double lightX, double lightY, double lightZ, double length)
    {
        return length > 0 ? ((x * lightX) + (y * lightY) + (z * (lightZ + 1))) / length : 0;
    }

    private static double Pow(double value, double exponent)
    {
        return value <= 0 ? 0 : DeterministicMath.Pow(value, exponent);
    }

    private static (double X, double Y, double Z) TurnClockwise(double angle, double x, double y, double z)
    {
        double sin = DeterministicMath.Sin(angle);
        double cos = DeterministicMath.Cos(angle);
        return ((x * cos) - (y * sin), (x * sin) + (y * cos), z);
    }

    /// <summary>A normal is lit as the turned normal without the turn, so that the lights turn the other way: the steps of <see cref="CameraPresets"/> inverted, in reverse order.</summary>
    private static (double X, double Y, double Z) TurnBack(Rotation3D rotation, double x, double y, double z)
    {
        double sin = DeterministicMath.Sin(rotation.Revolution.Radians);
        double cos = DeterministicMath.Cos(rotation.Revolution.Radians);
        (x, y) = ((x * cos) - (y * sin), (y * cos) + (x * sin));
        sin = DeterministicMath.Sin(rotation.Latitude.Radians);
        cos = DeterministicMath.Cos(rotation.Latitude.Radians);
        (y, z) = ((y * cos) - (z * sin), (z * cos) + (y * sin));
        sin = DeterministicMath.Sin(rotation.Longitude.Radians);
        cos = DeterministicMath.Cos(rotation.Longitude.Radians);
        (x, z) = ((x * cos) + (z * sin), (z * cos) - (x * sin));
        return (x, y, z);
    }

    private static Vector3 ToVector(LightIntensity light)
    {
        return new Vector3((float)light.Red, (float)light.Green, (float)light.Blue);
    }
}
