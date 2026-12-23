// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>
/// Maps the 3D Object and 3D Style properties to the legacy cameras, light rigs and materials that PowerPoint writes for them (FR-PPT-144,
/// T22.09.04). The properties stay in the preserved content of the shape, because the skew, the light positions and the intensities have no
/// counterpart.
/// </summary>
internal static class Legacy3DMapper
{
    private const int KeyOffset = 50000;
    private const int EdgeWidth = 13500;
    private const int DefaultDepth = 457200;
    private const int DefaultViewpoint = 1250000;

    /// <summary>Maps the 3D settings of a shape.</summary>
    /// <param name="context">The shape.</param>
    /// <returns>The scene and the shape settings, or <see langword="null"/> when the shape has none.</returns>
    internal static (Scene3D Scene, Shape3D Shape)? Map(ShapeFormatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        OfficeArtProperties properties = context.Properties;
        if (properties.GetBoolean(PropertyIds.ThreeDObjectBooleans, 3) != true)
        {
            return null;
        }

        int forward = Math.Max(properties.GetInt32(PropertyIds.ThreeDExtrudeForward, 0), 0);
        long depth = (long)forward + Math.Max(properties.GetInt32(PropertyIds.ThreeDExtrudeBackward, DefaultDepth), 0) - (2 * EdgeWidth);
        ColorSpec fill = properties.GetBoolean(PropertyIds.FillBooleans, 4) ?? DrawingDefaults.IsFilled(context.ShapeType)
            ? ColorRefMapper.Map(properties, PropertyIds.FillColor, ColorRefMapper.White, context.Reporter)
            : ColorRefMapper.Map(properties, PropertyIds.LineColor, 0, context.Reporter);
        ColorSpec extrusion = properties.Has(PropertyIds.ThreeDExtrusionColor)
            ? ColorRefMapper.Map(properties, PropertyIds.ThreeDExtrusionColor, ColorRefMapper.White, context.Reporter)
            : fill;
        var edge = new Bevel3D(new Length(EdgeWidth), new Length(EdgeWidth), BevelPreset.Angle);
        var rotation = new Rotation3D(
            AnchorMapper.ToAngle(-(long)properties.GetInt32(PropertyIds.ThreeDXRotationAngle, 0)),
            AnchorMapper.ToAngle(properties.GetInt32(PropertyIds.ThreeDYRotationAngle, 0)),
            Angle.Zero);
        var scene = new Scene3D(new Camera3D(GetCamera(properties), null, null, rotation), GetLight(properties), null);
        var shape = new Shape3D(
            forward == 0 ? null : new Length(forward),
            new Length(Math.Max(depth, 0)),
            null,
            GetMaterial(properties),
            edge,
            edge,
            extrusion,
            fill);
        return (scene, shape);
    }

    // The viewpoint gives the side that the extrusion shows; the oblique and the perspective cameras are in the same order. PowerPoint knows the
    // viewpoints of its own cameras only and takes one camera for all others.
    private static PresetCamera GetCamera(OfficeArtProperties properties)
    {
        int x = properties.GetInt32(PropertyIds.ThreeDXViewpoint, DefaultViewpoint);
        int y = properties.GetInt32(PropertyIds.ThreeDYViewpoint, -DefaultViewpoint);
        if ((x != 0 && Math.Abs((long)x) != DefaultViewpoint) || (y != 0 && Math.Abs((long)y) != DefaultViewpoint))
        {
            return PresetCamera.LegacyObliqueTopLeft;
        }

        int column = Math.Sign(x) + 1;
        int row = Math.Sign(y) + 1;
        bool isParallel = properties.GetBoolean(PropertyIds.ThreeDStyleBooleans, 2) ?? true;
        return (isParallel ? PresetCamera.LegacyObliqueTopLeft : PresetCamera.LegacyPerspectiveTopLeft) + (row * 3) + column;
    }

    private static LightRig3D GetLight(OfficeArtProperties properties)
    {
        bool isDefault = properties.GetInt32(PropertyIds.ThreeDAmbientIntensity, 20000) == 20000
            && properties.GetInt32(PropertyIds.ThreeDKeyIntensity, 38000) == 38000
            && properties.GetInt32(PropertyIds.ThreeDFillIntensity, 38000) == 38000;
        int x = properties.GetInt32(PropertyIds.ThreeDKeyX, KeyOffset);
        int y = properties.GetInt32(PropertyIds.ThreeDKeyY, 0);

        // PowerPoint knows the nine places of the light that its dialog offered.
        bool isKnown = isDefault && (x == 0 || Math.Abs((long)x) == KeyOffset) && (y == 0 || Math.Abs((long)y) == KeyOffset);
        (LightRigType rig, LightRigDirection direction) = !isKnown
            ? (LightRigType.LegacyFlat1, LightRigDirection.Right)
            : (Math.Sign(x), Math.Sign(y)) switch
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

    private static PresetMaterial GetMaterial(OfficeArtProperties properties)
    {
        if (properties.GetUInt32(PropertyIds.ThreeDRenderMode, 0) == 1)
        {
            return PresetMaterial.LegacyWireframe;
        }

        const int Shiny = 80000;
        const int DefaultDiffuse = 0x10000;
        const int MetalDiffuse = 43712;
        int diffuse = properties.GetInt32(PropertyIds.ThreeDDiffuseAmount, DefaultDiffuse);
        if (properties.GetInt32(PropertyIds.ThreeDSpecularAmount, 0) != Shiny)
        {
            return PresetMaterial.LegacyMatte;
        }

        return diffuse == DefaultDiffuse
            ? PresetMaterial.LegacyPlastic
            : diffuse == MetalDiffuse && properties.GetBoolean(PropertyIds.ThreeDObjectBooleans, 2) == true ? PresetMaterial.LegacyMetal : PresetMaterial.LegacyMatte;
    }
}
