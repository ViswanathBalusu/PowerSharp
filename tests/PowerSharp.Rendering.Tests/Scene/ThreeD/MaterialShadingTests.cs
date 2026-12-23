// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.ThreeD;

/// <summary>The light on surfaces (T10.14.03). Expected values are the formula of the remarks of <see cref="MaterialPresets"/>, computed by hand from the tables.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-FMT-038")]
[Requirement("FR-FMT-186")]
public sealed class MaterialShadingTests
{
    private static readonly ColorF s_gray = new(0.75f, 0.75f, 0.75f, 1);

    /// <summary>The rig legacyFlat1 has the ambient light 0.585 and two lights from the front of 0.58 and 0.29.</summary>
    [TestMethod]
    public void Matte_AddsTheLightsByTheirCosines()
    {
        MaterialShading shading = Create(PresetMaterial.Matte, LightRigType.LegacyFlat1);

        AssertLight(shading.Facing, 1.455, 0);
        AssertLight(shading.Shade(0.6, 0, 0.8), 0.585 + (0.8 * 0.87), 0);

        // At the side the light from behind, which is negative, has the cosine 0 too.
        AssertLight(shading.Shade(1, 0, 0), 0.585, 0);
        AssertLight(shading.Shade(0, 0, -1), 0.585 - 0.29, 0);
    }

    /// <summary>The highlight of plastic: 0.576 times the light 0.58 to the front, whose mirror image has the cosine 2·0.8² − 1 = 0.28.</summary>
    [TestMethod]
    public void Plastic_HasAHighlight()
    {
        MaterialShading shading = Create(PresetMaterial.Plastic, LightRigType.LegacyFlat1);

        AssertLight(shading.Facing, 1.455, 0.576 * 0.58);
        AssertLight(shading.Shade(0.6, 0, 0.8), 1.281, 0.576 * 0.58 * Math.Pow(0.28, 11.8));
    }

    /// <summary>Powder mixes half of white into the color; flat ignores the light and keeps its color.</summary>
    [TestMethod]
    public void Powder_IsWhitened_AndFlat_KeepsItsColor()
    {
        SurfaceLight powder = Create(PresetMaterial.Powder, LightRigType.LegacyHarsh1).Facing;
        Assert.AreEqual((0.047 + 0.798 + 0.22) / 2, powder.Factor.X, 1e-5);
        Assert.AreEqual(Math.Min(1, ((0.047 + 0.798 + 0.22) / 2) + (0.296 * 0.798)), powder.Summand.X, 1e-5);

        Assert.AreEqual(1f, Create(PresetMaterial.Flat, LightRigType.LegacyHarsh2).Facing.Factor.X, 1e-5f);
    }

    /// <summary>The first light of legacyFlat3 comes from the left; the direction "left" turns it by 270 degrees clockwise, which is from the bottom.</summary>
    [TestMethod]
    [DataRow(LightRigDirection.Top, -1, 0)]
    [DataRow(LightRigDirection.Right, 0, -1)]
    [DataRow(LightRigDirection.Bottom, 1, 0)]
    [DataRow(LightRigDirection.Left, 0, 1)]
    public void Direction_TurnsTheRigClockwise(LightRigDirection direction, int x, int y)
    {
        MaterialShading shading = Create(PresetMaterial.Matte, LightRigType.LegacyFlat3, direction);

        double brightest = new[] { (1, 0), (0, 1), (-1, 0), (0, -1) }.Max(side => shading.Shade(side.Item1, side.Item2, 0).Factor.X);
        Assert.AreEqual(brightest, shading.Shade(x, y, 0).Factor.X, 1e-6);
    }

    /// <summary>A rotation of the rig replaces its direction; a normal is lit as the turned normal is without it.</summary>
    [TestMethod]
    [DataRow(20, 0, 0)]
    [DataRow(0, 35, 0)]
    [DataRow(0, 0, 90)]
    [DataRow(20, 35, 50)]
    public void Rotation_LightsTheTurnedNormal(int latitude, int longitude, int revolution)
    {
        var rotation = new Rotation3D(Angle.FromDegrees(latitude), Angle.FromDegrees(longitude), Angle.FromDegrees(revolution));
        var turned = new MaterialShading(PresetMaterial.Matte, new LightRig3D(LightRigType.TwoPoint, LightRigDirection.Left, rotation));
        MaterialShading still = Create(PresetMaterial.Matte, LightRigType.TwoPoint);
        (double x, double y, double z) = (2 / 3d, -1 / 3d, 2 / 3d);

        // The rotation that the remarks of CameraPresets describe.
        (double sin, double cos) = Math.SinCos(longitude * Math.PI / 180);
        (double a, double c) = ((x * cos) - (z * sin), (x * sin) + (z * cos));
        (sin, cos) = Math.SinCos(latitude * Math.PI / 180);
        (double b, c) = ((y * cos) + (c * sin), (c * cos) - (y * sin));
        (sin, cos) = Math.SinCos(revolution * Math.PI / 180);
        (a, b) = ((a * cos) + (b * sin), (b * cos) - (a * sin));

        Assert.AreEqual(still.Shade(a, b, c).Factor.X, turned.Shade(x, y, z).Factor.X, 1e-5);
    }

    /// <summary>The three blend layers give a color what the formula gives it: multiplied, then dodged, then screened.</summary>
    [TestMethod]
    [DataRow(0.4f, 0f)]
    [DataRow(0.9f, 0.3f)]
    [DataRow(1.2f, 0f)]
    [DataRow(1.1f, 0.5f)]
    [DataRow(2f, 0.25f)]
    [DataRow(0.5f, 1f)]
    public void Layers_AreTheLight(float factor, float summand)
    {
        var light = new SurfaceLight(new Vector3(factor), new Vector3(summand));
        foreach (float color in new[] { 0, 0.2f, 0.5f, 0.75f, 1 })
        {
            float value = color * light.Multiply.R;
            value = value <= 0 ? 0 : light.Dodge.R >= 1 ? 1 : Math.Min(1, value / (1 - light.Dodge.R));
            value = value + light.Screen.R - (value * light.Screen.R);

            Assert.AreEqual(Math.Min(1, (color * factor) + summand), value, 1e-3f);
            Assert.AreEqual(value, light.Apply(new ColorF(color, color, color, 1)).R, 1e-3f);
        }
    }

    [TestMethod]
    public void EveryMaterialAndRig_GivesFiniteLight()
    {
        foreach (PresetMaterial material in Enum.GetValues<PresetMaterial>())
        {
            foreach (LightRigType rig in Enum.GetValues<LightRigType>())
            {
                MaterialShading shading = Create(material, rig);
                foreach (SurfaceLight light in new[] { shading.Facing, shading.Shade(1, 0, 0), shading.Shade(0, -0.6, 0.8), shading.Shade(0, 0, -1) })
                {
                    ColorF color = light.Apply(s_gray);
                    Assert.IsTrue(color is { R: >= 0 and <= 1, G: >= 0 and <= 1, B: >= 0 and <= 1 }, $"{material} {rig}");
                }
            }
        }
    }

    private static MaterialShading Create(PresetMaterial material, LightRigType rig, LightRigDirection direction = LightRigDirection.Top)
    {
        return new MaterialShading(material, new LightRig3D(rig, direction, null));
    }

    private static void AssertLight(SurfaceLight light, double factor, double summand)
    {
        Assert.AreEqual(factor, light.Factor.X, 1e-5);
        Assert.AreEqual(factor, light.Factor.Z, 1e-5);
        Assert.AreEqual(summand, light.Summand.X, 1e-5);
    }
}
