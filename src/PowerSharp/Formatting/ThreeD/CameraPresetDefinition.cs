// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>How a camera preset projects a scene onto the slide (FR-FMT-185).</summary>
/// <remarks>Maps to ST_PresetCameraType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum CameraProjection
{
    /// <summary>Parallel projection along the view axis: depth does not change where a point is drawn. The isometric presets are orthographic cameras with a rotation.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    Orthographic,

    /// <summary>Parallel projection at a slant: a point is shifted along <see cref="CameraPresetDefinition.SideX"/> and <see cref="CameraPresetDefinition.SideY"/> in proportion to its depth.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    Oblique,

    /// <summary>Central projection: how far from the eye axis a point is drawn depends on its depth and on the field of view.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    Perspective,
}

/// <summary>
/// The definition of a camera preset (FR-FMT-185): the rotation of the scene, the kind of projection and the default field of view.
/// <see cref="CameraPresets"/> describes the coordinate system and how the values are applied.
/// </summary>
/// <remarks>Maps to ST_PresetCameraType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed class CameraPresetDefinition
{
    internal CameraPresetDefinition(Rotation3D rotation, CameraProjection projection, Angle fieldOfView, int sideX, int sideY, double depthScale)
    {
        Rotation = rotation;
        Projection = projection;
        FieldOfView = fieldOfView;
        SideX = sideX;
        SideY = sideY;
        DepthScale = depthScale;
    }

    /// <summary>Gets the rotation of the scene, each angle at least 0 and less than 360 degrees. An <c>a:rot</c> child of the camera replaces it.</summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public Rotation3D Rotation { get; }

    /// <summary>Gets the kind of projection.</summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public CameraProjection Projection { get; }

    /// <summary>Gets the default field of view, used when the camera has no <c>fov</c>. It has an effect only for <see cref="CameraProjection.Perspective"/>.</summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public Angle FieldOfView { get; }

    /// <summary>
    /// Gets the horizontal side the preset is named after: -1 for left, 1 for right, 0 for neither. An oblique camera draws depth along
    /// it; a legacy perspective camera has its eye beyond that side of the shape. It is 0 for all other presets.
    /// </summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public int SideX { get; }

    /// <summary>Gets the vertical side the preset is named after: -1 for top, 1 for bottom, 0 for neither. See <see cref="SideX"/>.</summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public int SideY { get; }

    /// <summary>Gets the distance an oblique camera shifts a point per unit of depth; 0 for the other projections.</summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public double DepthScale { get; }
}
