// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// Writes a <see cref="Scene3D"/> as <c>a:scene3d</c> and a <see cref="Shape3D"/> as <c>a:sp3d</c>, the inverse of <see cref="ThreeDReader"/> (spec 10 section 5.9, SR-FMT-100 to
/// SR-FMT-105). One writer serves every container that holds them: the container's writer calls <see cref="WriteScene"/> or <see cref="WriteShape"/> at the schema position of
/// the element (in <c>a:spPr</c> and <c>a:bodyPr</c> the scene comes before the shape, and both after the effect properties).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The children are written in schema order, <c>a:camera</c>, <c>a:lightRig</c>, <c>a:backdrop</c> for the scene, and <c>a:bevelT</c>, <c>a:bevelB</c>,
/// <c>a:extrusionClr</c>, <c>a:contourClr</c> for the shape, followed by what the reader kept (the extension list last in a file that has one). The attributes of each element
/// are written in the order of its complex type. A <see langword="null"/> record writes nothing.
/// </para>
/// <para>
/// <b>Defaults.</b> An optional attribute that the record holds as <see langword="null"/> is left out; one that the record holds is written, also when it is the schema default,
/// because the reader returns <see langword="null"/> for an attribute that the file did not write (<c>z</c>, <c>extrusionH</c>, <c>contourW</c>, <c>prstMaterial</c>,
/// <c>fov</c>, <c>zoom</c>, <c>w</c>, <c>h</c> and the bevel <c>prst</c>). Required attributes are always written, except <c>prst</c>, <c>rig</c> and <c>dir</c> of a
/// <c>Unknown</c> member that has no raw token, which only a file without the attribute gives.
/// </para>
/// <para>
/// <b>What the records cannot hold.</b> The <see cref="ThreeDReadDetails"/> that the reader returned beside the record is given back here: a required child that the file left out
/// stays out while the record holds its implied value; a color element that had no color stays empty while the record holds <see cref="ThreeDReader.ImpliedColor"/>; the elements
/// that the reader kept go back at the end of the element that held them, a repeated child right behind the first. A token outside its simple type is written from the raw token of
/// the record. Details whose element the record no longer has are left out.
/// </para>
/// </remarks>
internal static class ThreeDWriter
{
    private static readonly PptxAttributeOrder s_cameraOrder = new("prst", "fov", "zoom");
    private static readonly PptxAttributeOrder s_rotationOrder = new("lat", "lon", "rev");
    private static readonly PptxAttributeOrder s_lightRigOrder = new("rig", "dir");
    private static readonly PptxAttributeOrder s_anchorOrder = new("x", "y", "z");
    private static readonly PptxAttributeOrder s_vectorOrder = new("dx", "dy", "dz");
    private static readonly PptxAttributeOrder s_shapeOrder = new("z", "extrusionH", "contourW", "prstMaterial");
    private static readonly PptxAttributeOrder s_bevelOrder = new("w", "h", "prst");

    /// <summary>Registers on the root of the part the namespaces that the writer uses: <c>a</c> (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        _ = namespaces.UseKnown(DrawingColorWriter.DefaultPrefix);
    }

    /// <summary>Writes a scene as <c>a:scene3d</c> (SR-FMT-100).</summary>
    /// <param name="writer">The part writer, with the container element open and the children that precede the scene written.</param>
    /// <param name="scene">The scene, or <see langword="null"/> to write nothing.</param>
    /// <param name="details">What the reader kept beside the scene (<see cref="ThreeDSceneReadResult.Details"/>), or <see langword="null"/> for a scene that was not read.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <param name="blipHost">The part that is written, for the relationships in what the element keeps as raw XML, or <see langword="null"/> when it was read without a part.</param>
    /// <param name="elementPrefix">The prefix of the element itself when it is not one of DrawingML (<c>dgm:scene3d</c>, <c>dgm:sp3d</c>), or <see langword="null"/>.</param>
    /// <param name="writeAttributes">Writes more attributes of the element, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    public static bool WriteScene(PptxXmlWriter writer, Scene3D? scene, ThreeDReadDetails? details = null, string prefix = DrawingColorWriter.DefaultPrefix, IBlipWriteHost? blipHost = null, string? elementPrefix = null, Action? writeAttributes = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);
        if (scene is null)
        {
            return false;
        }

        ThreeDReadDetails read = (details ?? ThreeDReadDetails.Empty).Bind(blipHost);
        writer.StartElement(elementPrefix ?? prefix, ThreeDReader.SceneName);
        writeAttributes?.Invoke();
        if (!(read.IsChildAbsent(ThreeDReader.CameraName) && scene.Camera.Equals(ThreeDReader.ImpliedCamera)))
        {
            WriteCamera(writer, scene.Camera, read, prefix);
        }

        if (!(read.IsChildAbsent(ThreeDReader.LightRigName) && scene.LightRig.Equals(ThreeDReader.ImpliedLightRig)))
        {
            WriteLightRig(writer, scene.LightRig, read, prefix);
        }

        if (scene.Backdrop is { } backdrop)
        {
            WriteBackdrop(writer, backdrop, read, prefix);
        }

        WritePreserved(writer, read, ThreeDReader.SceneName);
        writer.EndElement();
        return true;
    }

    /// <summary>Writes a 3D format as <c>a:sp3d</c> (SR-FMT-104).</summary>
    /// <param name="writer">The part writer, with the container element open and the children that precede the 3D format written.</param>
    /// <param name="shape">The 3D format, or <see langword="null"/> to write nothing.</param>
    /// <param name="details">What the reader kept beside the format (<see cref="ThreeDShapeReadResult.Details"/>), or <see langword="null"/> for a format that was not read.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <param name="blipHost">The part that is written, for the relationships in what the element keeps as raw XML, or <see langword="null"/> when it was read without a part.</param>
    /// <param name="elementPrefix">The prefix of the element itself when it is not one of DrawingML (<c>dgm:scene3d</c>, <c>dgm:sp3d</c>), or <see langword="null"/>.</param>
    /// <param name="writeAttributes">Writes more attributes of the element, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    public static bool WriteShape(PptxXmlWriter writer, Shape3D? shape, ThreeDReadDetails? details = null, string prefix = DrawingColorWriter.DefaultPrefix, IBlipWriteHost? blipHost = null, string? elementPrefix = null, Action? writeAttributes = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);
        if (shape is null)
        {
            return false;
        }

        ThreeDReadDetails read = (details ?? ThreeDReadDetails.Empty).Bind(blipHost);
        writer.StartElement(elementPrefix ?? prefix, ThreeDReader.ShapeName, s_shapeOrder);
        if (shape.Z is { } z)
        {
            writer.WriteCoordinate("z", z, CoordinateType.Coordinate);
        }

        if (shape.ExtrusionHeight is { } extrusionHeight)
        {
            writer.WriteCoordinate("extrusionH", extrusionHeight, CoordinateType.PositiveCoordinate);
        }

        if (shape.ContourWidth is { } contourWidth)
        {
            writer.WriteCoordinate("contourW", contourWidth, CoordinateType.PositiveCoordinate);
        }

        if (shape.Material is { } material)
        {
            string? token = (uint)material < (uint)PresetMaterialTokens.Count ? PresetMaterialTokens.GetToken(material) : shape.RawMaterialToken;
            if (token is not null)
            {
                writer.WriteAttribute("prstMaterial", token);
            }
        }

        writeAttributes?.Invoke();
        if (shape.Top is { } top)
        {
            WriteBevel(writer, ThreeDReader.TopBevelName, top, read, prefix);
        }

        if (shape.Bottom is { } bottom)
        {
            WriteBevel(writer, ThreeDReader.BottomBevelName, bottom, read, prefix);
        }

        if (shape.ExtrusionColor is { } extrusionColor)
        {
            WriteColor(writer, ThreeDReader.ExtrusionColorName, extrusionColor, read, prefix);
        }

        if (shape.ContourColor is { } contourColor)
        {
            WriteColor(writer, ThreeDReader.ContourColorName, contourColor, read, prefix);
        }

        WritePreserved(writer, read, ThreeDReader.ShapeName);
        writer.EndElement();
        return true;
    }

    // ---- scene -------------------------------------------------------------------------------------------------------------------------

    private static void WriteCamera(PptxXmlWriter writer, Camera3D camera, ThreeDReadDetails details, string prefix)
    {
        writer.StartElement(prefix, ThreeDReader.CameraName, s_cameraOrder);
        string? token = (uint)camera.Preset < (uint)PresetCameraTokens.Count ? PresetCameraTokens.GetToken(camera.Preset) : camera.RawPresetToken;
        if (token is not null)
        {
            writer.WriteAttribute("prst", token);
        }

        if (camera.FieldOfView is { } fieldOfView)
        {
            writer.WriteAngle("fov", fieldOfView, AngleType.FovAngle);
        }

        if (camera.Zoom is { } zoom)
        {
            writer.WritePercentage("zoom", zoom, PercentageType.PositivePercentage);
        }

        if (camera.Rotation is { } rotation)
        {
            WriteRotation(writer, ThreeDReader.CameraName, rotation, details, prefix);
        }

        End(writer, details, ThreeDReader.CameraName);
    }

    internal static void WriteLightRig(PptxXmlWriter writer, LightRig3D rig, ThreeDReadDetails details, string prefix)
    {
        writer.StartElement(prefix, ThreeDReader.LightRigName, s_lightRigOrder);
        string? rigToken = (uint)rig.Rig < (uint)LightRigTypeTokens.Count ? LightRigTypeTokens.GetToken(rig.Rig) : rig.RawRigToken;
        if (rigToken is not null)
        {
            writer.WriteAttribute("rig", rigToken);
        }

        string? directionToken = (uint)rig.Direction < (uint)LightRigDirectionTokens.Count ? LightRigDirectionTokens.GetToken(rig.Direction) : rig.RawDirectionToken;
        if (directionToken is not null)
        {
            writer.WriteAttribute("dir", directionToken);
        }

        if (rig.Rotation is { } rotation)
        {
            WriteRotation(writer, ThreeDReader.LightRigName, rotation, details, prefix);
        }

        End(writer, details, ThreeDReader.LightRigName);
    }

    // The a:rot of a camera or of a light rig; the path names it for the elements that the reader kept inside and behind it.
    private static void WriteRotation(PptxXmlWriter writer, string parent, Rotation3D rotation, ThreeDReadDetails details, string prefix)
    {
        writer.StartElement(prefix, ThreeDReader.RotationName, s_rotationOrder);
        writer.WriteAngle("lat", rotation.Latitude, AngleType.PositiveFixedAngle);
        writer.WriteAngle("lon", rotation.Longitude, AngleType.PositiveFixedAngle);
        writer.WriteAngle("rev", rotation.Revolution, AngleType.PositiveFixedAngle);
        End(writer, details, parent + "/" + ThreeDReader.RotationName);
    }

    private static void WriteBackdrop(PptxXmlWriter writer, Backdrop3D backdrop, ThreeDReadDetails details, string prefix)
    {
        writer.StartElement(prefix, ThreeDReader.BackdropName);
        if (!(details.IsChildAbsent(ThreeDReader.AnchorName) && backdrop.Anchor.Equals(ThreeDReader.ImpliedAnchor)))
        {
            writer.StartElement(prefix, ThreeDReader.AnchorName, s_anchorOrder);
            writer.WriteCoordinate("x", backdrop.Anchor.X, CoordinateType.Coordinate);
            writer.WriteCoordinate("y", backdrop.Anchor.Y, CoordinateType.Coordinate);
            writer.WriteCoordinate("z", backdrop.Anchor.Z, CoordinateType.Coordinate);
            End(writer, details, ThreeDReader.AnchorName);
        }

        if (!(details.IsChildAbsent(ThreeDReader.NormalName) && backdrop.Normal.Equals(ThreeDReader.ImpliedNormal)))
        {
            WriteVector(writer, ThreeDReader.NormalName, backdrop.Normal, details, prefix);
        }

        if (!(details.IsChildAbsent(ThreeDReader.UpName) && backdrop.Up.Equals(ThreeDReader.ImpliedUp)))
        {
            WriteVector(writer, ThreeDReader.UpName, backdrop.Up, details, prefix);
        }

        End(writer, details, ThreeDReader.BackdropName);
    }

    private static void WriteVector(PptxXmlWriter writer, string name, Vector3D vector, ThreeDReadDetails details, string prefix)
    {
        writer.StartElement(prefix, name, s_vectorOrder);
        writer.WriteCoordinate("dx", vector.Dx, CoordinateType.Coordinate);
        writer.WriteCoordinate("dy", vector.Dy, CoordinateType.Coordinate);
        writer.WriteCoordinate("dz", vector.Dz, CoordinateType.Coordinate);
        End(writer, details, name);
    }

    // ---- shape -------------------------------------------------------------------------------------------------------------------------

    internal static void WriteBevel(PptxXmlWriter writer, string name, Bevel3D bevel, ThreeDReadDetails details, string prefix)
    {
        writer.StartElement(prefix, name, s_bevelOrder);
        if (bevel.Width is { } width)
        {
            writer.WriteCoordinate("w", width, CoordinateType.PositiveCoordinate);
        }

        if (bevel.Height is { } height)
        {
            writer.WriteCoordinate("h", height, CoordinateType.PositiveCoordinate);
        }

        if (bevel.Preset is { } preset)
        {
            string? token = (uint)preset < (uint)BevelPresetTokens.Count ? BevelPresetTokens.GetToken(preset) : bevel.RawPresetToken;
            if (token is not null)
            {
                writer.WriteAttribute("prst", token);
            }
        }

        End(writer, details, name);
    }

    // a:extrusionClr or a:contourClr; a color that the file left out stays out while the record holds the color it was read as.
    private static void WriteColor(PptxXmlWriter writer, string name, ColorSpec color, ThreeDReadDetails details, string prefix)
    {
        writer.StartElement(prefix, name);
        if (!(details.IsColorAbsent(name) && color.Equals(ThreeDReader.ImpliedColor)))
        {
            DrawingColorWriter.WriteChoice(writer, color, prefix);
        }

        End(writer, details, name);
    }

    // ---- preserved content -------------------------------------------------------------------------------------------------------------

    // Writes what the reader kept inside the element, ends it, and writes a repeated occurrence of the element right behind it.
    private static void End(PptxXmlWriter writer, ThreeDReadDetails details, string path)
    {
        WritePreserved(writer, details, path);
        writer.EndElement();
        WritePreserved(writer, details, ThreeDReadDetails.AfterPrefix + path);
    }

    private static void WritePreserved(PptxXmlWriter writer, ThreeDReadDetails details, string parent)
    {
        foreach (FillPreservedElement element in details.PreservedElements)
        {
            if (string.Equals(element.Parent, parent, StringComparison.Ordinal))
            {
                element.Write(writer);
            }
        }
    }
}
