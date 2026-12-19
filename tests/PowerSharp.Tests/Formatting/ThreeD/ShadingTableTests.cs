// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.ThreeD;

/// <summary>
/// Tests of the shading definitions of T10.04.05 (<see cref="LightRigPresets"/> and <see cref="MaterialPresets"/>, FR-FMT-186):
/// completeness, value ranges and agreement with colors measured in PowerPoint renders.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-186")]
public sealed class ShadingTableTests
{
    private static IEnumerable<LightRigType> Rigs => Enum.GetValues<LightRigType>().Where(static r => r != LightRigType.Unknown);

    private static IEnumerable<PresetMaterial> Materials => Enum.GetValues<PresetMaterial>().Where(static m => m != PresetMaterial.Unknown);

    [TestMethod]
    public void RigTable_HasEveryRig()
    {
        Assert.AreEqual(27, LightRigPresets.Count);
        Assert.AreEqual(27, Rigs.Select(LightRigPresets.Get).Distinct().Count());
    }

    [TestMethod]
    public void MaterialTable_HasEveryMaterial()
    {
        Assert.AreEqual(15, MaterialPresets.Count);
        Assert.AreEqual(15, Materials.Select(MaterialPresets.Get).Distinct().Count());
    }

    [TestMethod]
    public void RigLights_HaveUnitDirectionsAndAnIntensity()
    {
        foreach (LightRigType rig in Rigs)
        {
            LightRigDefinition definition = LightRigPresets.Get(rig);
            Assert.IsGreaterThan(0, definition.Lights.Count, rig.ToString());
            Assert.IsTrue(Channels(definition.Ambient).All(static v => v is >= 0 and <= 2), rig.ToString());
            foreach (RigLight light in definition.Lights)
            {
                Assert.AreEqual(1, (light.X * light.X) + (light.Y * light.Y) + (light.Z * light.Z), 1e-12, rig.ToString());
                Assert.IsTrue(Channels(light.Diffuse).All(static v => Math.Abs(v) <= 2), rig.ToString());
                Assert.IsTrue(Channels(light.Specular).All(static v => v is >= 0 and <= 4), rig.ToString());
                Assert.IsTrue(light.Diffuse != default || light.Specular != default, rig.ToString());
            }
        }
    }

    [TestMethod]
    public void Materials_HaveResponsesInRange()
    {
        foreach (PresetMaterial material in Materials)
        {
            MaterialDefinition d = MaterialPresets.Get(material);
            double[] shares = [d.Emission, d.Ambient, d.Diffuse, d.Whitening, d.EdgeStrength, d.EdgeLevel, d.FacingOpacity, d.EdgeOpacity];
            Assert.IsTrue(shares.All(static v => v is >= 0 and <= 1), material.ToString());
            Assert.IsTrue(d.Specular >= 0 && d.Specular + d.SpecularTint >= 0, material.ToString());
            Assert.IsTrue(d.SpecularExponent >= 1 && d.EdgeExponent >= 1 && d.OpacityExponent >= 1, material.ToString());
        }
    }

    // The renders show no face of a wireframe, so that nothing of it was measured: it must not draw a fill.
    [TestMethod]
    public void LegacyWireframe_IsTransparent()
    {
        MaterialDefinition definition = MaterialPresets.Get(PresetMaterial.LegacyWireframe);
        Assert.AreEqual(0, definition.FacingOpacity);
        Assert.AreEqual(0, definition.EdgeOpacity);
    }

    [TestMethod]
    [DataRow(LightRigDirection.Top, 0)]
    [DataRow(LightRigDirection.TopRight, 45)]
    [DataRow(LightRigDirection.Right, 90)]
    [DataRow(LightRigDirection.BottomRight, 135)]
    [DataRow(LightRigDirection.Bottom, 180)]
    [DataRow(LightRigDirection.BottomLeft, 225)]
    [DataRow(LightRigDirection.Left, 270)]
    [DataRow(LightRigDirection.TopLeft, 315)]
    [DataRow(LightRigDirection.Unknown, 0)]
    public void DirectionAngle_IsClockwiseFromTop(LightRigDirection direction, int degrees)
    {
        Assert.AreEqual(Angle.FromDegrees(degrees), LightRigPresets.GetDirectionAngle(direction));
    }

    // Colors measured on balls in PowerPoint renders (16.0 build 20625) that were not used to fit the materials or the diffuse lights: rig,
    // material, direction, rotation of the rig in degrees (-1 for none), fill color, surface normal and the color drawn there on black.
    [TestMethod]
    [DataRow(LightRigType.LegacyFlat1, PresetMaterial.LegacyMatte, LightRigDirection.TopLeft, -1, -1, -1, 0x522665, 0.68, -0.61, 0.4068, 0x4D2360)]
    [DataRow(LightRigType.LegacyFlat1, PresetMaterial.LegacyMatte, LightRigDirection.TopLeft, -1, -1, -1, 0x522665, 0.17, -0.61, 0.774, 0x683080)]
    [DataRow(LightRigType.LegacyFlat2, PresetMaterial.Metal, LightRigDirection.BottomLeft, -1, -1, -1, 0x128918, 0.65, -0.01, 0.7599, 0x0A4D0E)]
    [DataRow(LightRigType.LegacyFlat2, PresetMaterial.Metal, LightRigDirection.BottomLeft, -1, -1, -1, 0x128918, -0.04, 0.14, 0.9893, 0x0D6B12)]
    [DataRow(LightRigType.LegacyFlat3, PresetMaterial.SoftEdge, LightRigDirection.Left, -1, -1, -1, 0x950E81, 0.38, -0.85, 0.3648, 0x913183)]
    [DataRow(LightRigType.LegacyFlat3, PresetMaterial.SoftEdge, LightRigDirection.Left, -1, -1, -1, 0x950E81, 0.62, 0.32, 0.7164, 0x770B67)]
    [DataRow(LightRigType.LegacyFlat4, PresetMaterial.LegacyPlastic, LightRigDirection.Top, 19, 44, 222, 0x6B113D, 0.56, -0.58, 0.5916, 0x530C2F)]
    [DataRow(LightRigType.LegacyFlat4, PresetMaterial.LegacyPlastic, LightRigDirection.Top, 19, 44, 222, 0x6B113D, 0.65, -0.16, 0.7429, 0x541635)]
    [DataRow(LightRigType.LegacyNormal1, PresetMaterial.WarmMatte, LightRigDirection.Top, -1, -1, -1, 0x8D6C0F, -0.37, 0.08, 0.9256, 0xA17B13)]
    [DataRow(LightRigType.LegacyNormal1, PresetMaterial.WarmMatte, LightRigDirection.Top, -1, -1, -1, 0x8D6C0F, 0.05, -0.73, 0.6816, 0x80610D)]
    [DataRow(LightRigType.LegacyNormal2, PresetMaterial.Clear, LightRigDirection.TopLeft, -1, -1, -1, 0x39A1A0, 0.29, -0.61, 0.7374, 0x081818)]
    [DataRow(LightRigType.LegacyNormal2, PresetMaterial.Clear, LightRigDirection.TopLeft, -1, -1, -1, 0x39A1A0, -0.55, 0.41, 0.7276, 0x0C2424)]
    [DataRow(LightRigType.LegacyNormal3, PresetMaterial.LegacyMetal, LightRigDirection.TopLeft, -1, -1, -1, 0x939565, 0.17, 0.86, 0.4811, 0x3F402B)]
    [DataRow(LightRigType.LegacyNormal3, PresetMaterial.LegacyMetal, LightRigDirection.TopLeft, -1, -1, -1, 0x939565, -0.73, 0.2, 0.6535, 0x505237)]
    [DataRow(LightRigType.LegacyNormal4, PresetMaterial.TranslucentPowder, LightRigDirection.TopRight, 113, 23, 285, 0x224A6B, -0.64, -0.19, 0.7445, 0x0B0F13)]
    [DataRow(LightRigType.LegacyNormal4, PresetMaterial.TranslucentPowder, LightRigDirection.TopRight, 113, 23, 285, 0x224A6B, 0.35, -0.58, 0.7356, 0x303E4A)]
    [DataRow(LightRigType.LegacyHarsh1, PresetMaterial.Flat, LightRigDirection.Right, -1, -1, -1, 0x8A1E92, 0.95, -0.1, 0.2958, 0x69166F)]
    [DataRow(LightRigType.LegacyHarsh1, PresetMaterial.Flat, LightRigDirection.Right, -1, -1, -1, 0x8A1E92, -0.46, 0.26, 0.849, 0x891E91)]
    [DataRow(LightRigType.LegacyHarsh2, PresetMaterial.Matte, LightRigDirection.Top, -1, -1, -1, 0x8FAE2E, -0.58, 0.59, 0.5617, 0x101404)]
    [DataRow(LightRigType.LegacyHarsh2, PresetMaterial.Matte, LightRigDirection.Top, -1, -1, -1, 0x8FAE2E, -0.52, -0.34, 0.7836, 0x586B1B)]
    [DataRow(LightRigType.LegacyHarsh3, PresetMaterial.Powder, LightRigDirection.Left, -1, -1, -1, 0x9492A3, -0.7, 0.47, 0.5377, 0x86868A)]
    [DataRow(LightRigType.LegacyHarsh3, PresetMaterial.Powder, LightRigDirection.Left, -1, -1, -1, 0x9492A3, -0.82, -0.22, 0.5284, 0x4B4A4C)]
    [DataRow(LightRigType.LegacyHarsh4, PresetMaterial.SoftMetal, LightRigDirection.TopLeft, 190, 49, 280, 0xB61090, 0.26, 0.26, 0.9299, 0x0F000B)]
    [DataRow(LightRigType.LegacyHarsh4, PresetMaterial.SoftMetal, LightRigDirection.TopLeft, 190, 49, 280, 0xB61090, 0.53, -0.07, 0.8451, 0x0A0008)]
    [DataRow(LightRigType.ThreePoint, PresetMaterial.Plastic, LightRigDirection.Bottom, -1, -1, -1, 0x9E347F, -0.46, 0.77, 0.4422, 0x7B2863)]
    [DataRow(LightRigType.ThreePoint, PresetMaterial.Plastic, LightRigDirection.Bottom, -1, -1, -1, 0x9E347F, 0.41, 0.5, 0.7628, 0xB94397)]
    [DataRow(LightRigType.Balanced, PresetMaterial.DarkEdge, LightRigDirection.BottomRight, -1, -1, -1, 0xC65077, -0.22, 0.08, 0.9722, 0xAC4466)]
    [DataRow(LightRigType.Balanced, PresetMaterial.DarkEdge, LightRigDirection.BottomRight, -1, -1, -1, 0xC65077, -0.37, 0.89, 0.2665, 0x5B2638)]
    [DataRow(LightRigType.Soft, PresetMaterial.LegacyMatte, LightRigDirection.TopRight, -1, -1, -1, 0x5C4C3F, -0.43, -0.46, 0.7769, 0x4E4035)]
    [DataRow(LightRigType.Harsh, PresetMaterial.Metal, LightRigDirection.BottomRight, 357, 124, 41, 0x934C86, -0.52, 0.53, 0.6699, 0x301B2C)]
    [DataRow(LightRigType.Flood, PresetMaterial.SoftEdge, LightRigDirection.Right, -1, -1, -1, 0x57BA72, -0.25, 0.89, 0.3813, 0x2D3B31)]
    [DataRow(LightRigType.Contrasting, PresetMaterial.LegacyPlastic, LightRigDirection.Bottom, -1, -1, -1, 0x9B121E, -0.31, 0.35, 0.884, 0x9A121E)]
    [DataRow(LightRigType.Morning, PresetMaterial.WarmMatte, LightRigDirection.TopRight, -1, -1, -1, 0x2AC157, 0.14, 0.14, 0.9802, 0x1A7730)]
    [DataRow(LightRigType.Sunrise, PresetMaterial.Clear, LightRigDirection.BottomLeft, 250, 215, 20, 0xAB13C3, -0.01, 0.83, 0.5577, 0x390631)]
    [DataRow(LightRigType.Sunset, PresetMaterial.LegacyMetal, LightRigDirection.BottomRight, -1, -1, -1, 0x57B159, 0.05, 0.44, 0.8966, 0x1D3812)]
    [DataRow(LightRigType.Chilly, PresetMaterial.TranslucentPowder, LightRigDirection.Top, -1, -1, -1, 0x947411, -0.13, -0.88, 0.4568, 0x292518)]
    [DataRow(LightRigType.Freezing, PresetMaterial.Flat, LightRigDirection.Top, -1, -1, -1, 0x4579B2, 0.41, 0.65, 0.6398, 0x4476AE)]
    [DataRow(LightRigType.Flat, PresetMaterial.Matte, LightRigDirection.BottomRight, 31, 359, 158, 0xA593AE, -0.34, -0.4, 0.8511, 0xA391AD)]
    [DataRow(LightRigType.TwoPoint, PresetMaterial.Powder, LightRigDirection.BottomLeft, -1, -1, -1, 0x48B762, 0.56, 0.26, 0.7866, 0xC9FFD5)]
    [DataRow(LightRigType.Glow, PresetMaterial.SoftMetal, LightRigDirection.TopRight, -1, -1, -1, 0x05765A, -0.67, -0.46, 0.5827, 0x4FFFFE)]
    [DataRow(LightRigType.BrightRoom, PresetMaterial.Plastic, LightRigDirection.TopLeft, -1, -1, -1, 0x9C1D7E, 0.26, 0.92, 0.2933, 0xFF34E2)]
    public void Definitions_ReproduceMeasuredColor(
        LightRigType rig,
        PresetMaterial material,
        LightRigDirection direction,
        int latitude,
        int longitude,
        int revolution,
        int fill,
        double x,
        double y,
        double z,
        int drawn)
    {
        Rotation3D? rotation = latitude < 0
            ? null
            : new Rotation3D(Angle.FromDegrees(latitude), Angle.FromDegrees(longitude), Angle.FromDegrees(revolution));
        double[] actual = Shade(LightRigPresets.Get(rig), MaterialPresets.Get(material), direction, rotation, Bytes(fill), (x, y, z));
        double[] expected = Bytes(drawn);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(expected[i] * 255, actual[i] * 255, 6, $"channel {i}");
        }
    }

    [TestMethod]
    public void UnknownValues_ResolveToDefaults()
    {
        Assert.AreSame(LightRigPresets.Get(LightRigType.ThreePoint), LightRigPresets.Get(LightRigType.Unknown));
        Assert.AreSame(MaterialPresets.Get(PresetMaterial.WarmMatte), MaterialPresets.Get(PresetMaterial.Unknown));
    }

    [TestMethod]
    public void UndefinedValues_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => LightRigPresets.Get((LightRigType)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => LightRigPresets.GetDirectionAngle((LightRigDirection)9));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => MaterialPresets.Get((PresetMaterial)16));
    }

    private static double[] Channels(LightIntensity intensity)
    {
        return [intensity.Red, intensity.Green, intensity.Blue];
    }

    private static double[] Bytes(int rgb)
    {
        return [(rgb >> 16) / 255.0, ((rgb >> 8) & 255) / 255.0, (rgb & 255) / 255.0];
    }

    // The shading that the remarks of LightRigPresets and MaterialPresets describe, for an unrotated shape on black.
    private static double[] Shade(
        LightRigDefinition rig,
        MaterialDefinition material,
        LightRigDirection direction,
        Rotation3D? rotation,
        double[] color,
        (double X, double Y, double Z) normal)
    {
        // Turning the rig clockwise by an angle is turning the surface counterclockwise by it, which is what a revolution does.
        Rotation3D turn = rotation ?? new Rotation3D(default, default, LightRigPresets.GetDirectionAngle(direction));
        (double X, double Y, double Z) n = Rotate(turn, normal);
        (double X, double Y, double Z) v = Rotate(turn, (0, 0, 1));
        double facing = Math.Clamp(Dot(n, v), 0, 1);
        double[] diffuse = Channels(rig.Ambient).Select(a => a * material.Ambient).ToArray();
        double[] highlight = new double[3];
        foreach (RigLight light in rig.Lights)
        {
            (double X, double Y, double Z) l = (light.X, light.Y, light.Z);
            double cosine = Dot(n, l);
            double halfLength = Math.Sqrt(2 + (2 * Dot(l, v)));
            double shine = material.SpecularModel == SpecularModel.Reflection
                ? (2 * cosine * Dot(n, v)) - Dot(l, v)
                : (cosine + Dot(n, v)) / halfLength;
            shine = Math.Pow(Math.Max(0, shine), material.SpecularExponent);
            for (int i = 0; i < 3; i++)
            {
                diffuse[i] += material.Diffuse * Math.Max(0, cosine) * Channels(light.Diffuse)[i];
                highlight[i] += shine * Channels(light.Specular)[i];
            }
        }

        double edge = Math.Min(1, material.EdgeStrength * Math.Pow(1 - facing, material.EdgeExponent));
        double opacity = material.FacingOpacity + ((material.EdgeOpacity - material.FacingOpacity) * Math.Pow(1 - facing, material.OpacityExponent));
        double[] result = new double[3];
        for (int i = 0; i < 3; i++)
        {
            double lit = (color[i] + ((1 - color[i]) * material.Whitening)) * (material.Emission + diffuse[i]);
            double shine = Math.Max(0, (material.Specular + (material.SpecularTint * color[i])) * highlight[i]);
            result[i] = Math.Min(opacity, (((lit * (1 - edge)) + (material.EdgeLevel * edge)) * opacity) + shine);
        }

        return result;
    }

    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b)
    {
        return (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
    }

    private static (double X, double Y, double Z) Rotate(Rotation3D rotation, (double X, double Y, double Z) p)
    {
        (double sin, double cos) = Math.SinCos(rotation.Longitude.Radians);
        p = ((p.X * cos) - (p.Z * sin), p.Y, (p.X * sin) + (p.Z * cos));
        (sin, cos) = Math.SinCos(rotation.Latitude.Radians);
        p = (p.X, (p.Y * cos) + (p.Z * sin), (p.Z * cos) - (p.Y * sin));
        (sin, cos) = Math.SinCos(rotation.Revolution.Radians);
        return ((p.X * cos) + (p.Y * sin), (p.Y * cos) - (p.X * sin), p.Z);
    }
}
