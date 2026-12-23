// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>Maps the extrusion of a custom shape to the nearest 3D settings (FR-ODP-149).</summary>
/// <remarks>
/// The attributes are those of the 3D effects of the binary format, so they become the same legacy cameras, light rigs and materials. The cameras know the
/// viewpoints that the dialog of that format offered; the light has the nine places of its dialog. The skew, the origin, the brightness and the second light have no
/// counterpart, and the attributes stay in the preserved element.
/// </remarks>
internal static class ExtrusionMapper
{
    private const double DefaultDepthCentimeters = 1.27;
    private const double DefaultViewpoint = 3.472;
    private const double DefaultLight = 50_000;

    /// <summary>Applies the 3D settings to a shape.</summary>
    /// <param name="source">The element.</param>
    /// <param name="format">The format of the shape.</param>
    /// <returns><see langword="false"/> when the shape has no extrusion.</returns>
    public static bool Apply(EnhancedGeometry source, ShapeFormat format)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(format);
        if (!source.GetBoolean("extrusion"))
        {
            return false;
        }

        (Length depth, double forward) = ReadDepth(source.Get("extrusion-depth"));
        (double x, double y) = ReadPair(source.Get("extrusion-rotation-angle"));
        ColorSpec? color = (format.Fill as SolidFill)?.Color;
        var rotation = new Rotation3D(ToAngle(-x), ToAngle(y), Angle.Zero);
        format.Scene3D = new Scene3D(new Camera3D(ReadCamera(source), null, null, rotation), ReadLight(source), null);
        format.Shape3D = new Shape3D(
            forward == 0 ? null : new Length((long)Math.Round(depth.Emu * forward)),
            depth,
            null,
            ReadMaterial(source),
            null,
            null,
            color,
            null);
        return true;
    }

    // A length and the part of it that is in front of the shape.
    private static (Length Depth, double Forward) ReadDepth(string? text)
    {
        string[] parts = Split(text);
        Length depth = parts.Length > 0 && OdfLength.TryParse(parts[0], out Length read) && read >= Length.Zero ? read : Length.FromCentimeters(DefaultDepthCentimeters);
        return (depth, parts.Length > 1 && OdfNumber.TryParseDouble(parts[1], out double forward) && double.IsFinite(forward) ? Math.Clamp(forward, 0, 1) : 0);
    }

    private static PresetCamera ReadCamera(EnhancedGeometry source)
    {
        (double x, double y) = ReadVector(source.Get("extrusion-viewpoint"), DefaultViewpoint, -DefaultViewpoint);
        int column = Math.Sign(x) + 1;
        int row = Math.Sign(y) + 1;
        bool perspective = source.Element.GetAttribute(OdfNamespace.Dr3d, "projection") == "perspective";
        return (perspective ? PresetCamera.LegacyPerspectiveTopLeft : PresetCamera.LegacyObliqueTopLeft) + (row * 3) + column;
    }

    private static LightRig3D ReadLight(EnhancedGeometry source)
    {
        (double x, double y) = ReadVector(source.Get("extrusion-first-light-direction"), DefaultLight, 0);
        (LightRigType rig, LightRigDirection direction) = (Math.Sign(x), Math.Sign(y)) switch
        {
            (1, 0) => (LightRigType.LegacyFlat3, LightRigDirection.Bottom),
            (-1, 0) => (LightRigType.LegacyFlat3, LightRigDirection.Top),
            (0, 1) => (LightRigType.LegacyFlat3, LightRigDirection.Left),
            (0, -1) => (LightRigType.LegacyFlat3, LightRigDirection.Right),
            (1, 1) => (LightRigType.LegacyFlat2, LightRigDirection.Bottom),
            (-1, -1) => (LightRigType.LegacyFlat2, LightRigDirection.Top),
            (1, -1) => (LightRigType.LegacyFlat4, LightRigDirection.Bottom),
            (-1, 1) => (LightRigType.LegacyFlat4, LightRigDirection.Top),
            _ => (LightRigType.LegacyFlat1, LightRigDirection.Top),
        };
        return new LightRig3D(rig, direction, null);
    }

    private static PresetMaterial ReadMaterial(EnhancedGeometry source)
    {
        return source.Element.GetAttribute(OdfNamespace.Dr3d, "shade-mode") == "draft"
            ? PresetMaterial.LegacyWireframe
            : source.GetBoolean("extrusion-metal")
                ? PresetMaterial.LegacyMetal
                : OdfPercent.TryParse(source.Get("extrusion-specularity"), out Ratio specularity) && specularity > Ratio.Zero ? PresetMaterial.LegacyPlastic : PresetMaterial.LegacyMatte;
    }

    private static (double X, double Y) ReadPair(string? text)
    {
        string[] parts = Split(text);
        return parts.Length == 2 && OdfNumber.TryParseDouble(parts[0], out double x) && OdfNumber.TryParseDouble(parts[1], out double y) && double.IsFinite(x) && double.IsFinite(y) ? (x, y) : (0, 0);
    }

    // (x y z), with or without units; only the signs count.
    private static (double X, double Y) ReadVector(string? text, double defaultX, double defaultY)
    {
        string[] parts = Split(text?.Trim().TrimStart('(').TrimEnd(')'));
        return parts.Length == 3 && TryRead(parts[0], out double x) && TryRead(parts[1], out double y) ? (x, y) : (defaultX, defaultY);
    }

    private static bool TryRead(string text, out double value)
    {
        if (OdfNumber.TryParseDouble(text, out value))
        {
            return double.IsFinite(value);
        }

        bool isLength = OdfLength.TryParse(text, out Length length);
        value = length.Emu;
        return isLength;
    }

    private static string[] Split(string? text)
    {
        return text?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
    }

    private static Angle ToAngle(double degrees)
    {
        return Angle.FromDegrees(((degrees % 360) + 360) % 360);
    }
}
