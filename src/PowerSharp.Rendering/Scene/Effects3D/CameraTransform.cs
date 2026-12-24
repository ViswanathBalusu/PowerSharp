// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The projection of a camera (FR-SCN-185, spec 24 section 6.8.1). The table is <see cref="CameraPresets"/> of the core library, which
/// describes the coordinates; docs/rendering/3d-presets.md records how its values were measured.
/// </summary>
internal sealed class CameraTransform
{
    // A point at or behind the eye has no image; this share of the eye distance is the closest that is used.
    private const double NearestShare = 0.01;

    // A line has no height, but its width is still seen at an angle.
    private const float LeastExtent = 1;

    private readonly CameraPresetDefinition _definition;
    private readonly Rotation3D _rotation;
    private readonly double _fieldOfView;
    private readonly double _zoom;

    private CameraTransform(CameraPresetDefinition definition, Rotation3D rotation, Angle fieldOfView, double zoom)
    {
        _definition = definition;
        _rotation = rotation;
        _fieldOfView = fieldOfView.Degrees;
        _zoom = zoom;
    }

    /// <summary>Gets the projection of a preset without overrides.</summary>
    internal static CameraTransform Create(PresetCamera preset)
    {
        CameraPresetDefinition definition = CameraPresets.Get(preset);
        return new CameraTransform(definition, definition.Rotation, definition.FieldOfView, 1);
    }

    /// <summary>Gets the projection of a camera: its rotation, field of view and zoom replace those of the preset.</summary>
    internal static CameraTransform Create(Camera3D camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        CameraPresetDefinition definition = CameraPresets.Get(camera.Preset);
        return new CameraTransform(
            definition,
            camera.Rotation ?? definition.Rotation,
            camera.FieldOfView ?? definition.FieldOfView,
            camera.Zoom is { } zoom ? zoom.Percent / 100 : 1);
    }

    /// <summary>Gets where a point is drawn.</summary>
    /// <param name="point">The point in points from the centre of the shape: x right, y down, z at the viewer.</param>
    /// <param name="shape">The size of the box of the shape in points, which places the eye of the legacy perspective presets.</param>
    internal Vector2 Project(Vector3 point, SizeF shape)
    {
        double x = point.X;
        double y = point.Y;
        double z = point.Z;
        (double sin, double cos) = Turn(_rotation.Longitude);
        (x, z) = ((x * cos) - (z * sin), (x * sin) + (z * cos));
        (sin, cos) = Turn(_rotation.Latitude);
        (y, z) = ((y * cos) + (z * sin), (z * cos) - (y * sin));
        (sin, cos) = Turn(_rotation.Revolution);
        (x, y) = ((x * cos) + (y * sin), (y * cos) - (x * sin));

        int sideX = _definition.SideX;
        int sideY = _definition.SideY;
        if (_definition.Projection == CameraProjection.Oblique && (sideX | sideY) != 0)
        {
            double shift = z * _definition.DepthScale / Math.Sqrt((sideX * sideX) + (sideY * sideY));
            x -= shift * sideX;
            y -= shift * sideY;
        }
        else if (IsPerspective)
        {
            double distance = CameraPresets.EyeDistanceScale.ToPoints() / DeterministicMath.Tan(_fieldOfView * Math.PI / 360);
            double margin = CameraPresets.LegacyEyeMargin.ToPoints();
            double eyeX = sideX * ((shape.Width / 2) + margin);
            double eyeY = sideY * ((shape.Height / 2) + margin);
            double scale = distance / Math.Max(distance - z, distance * NearestShare);
            x = eyeX + ((x - eyeX) * scale);
            y = eyeY + ((y - eyeY) * scale);
        }

        return new Vector2((float)(x * _zoom), (float)(y * _zoom));
    }

    /// <summary>Gets the zoom: 1 for the size of the shape.</summary>
    internal double Zoom => _zoom;

    /// <summary>Gets a value indicating whether the affine map of <see cref="GetAffine"/> is only close to the view of the camera.</summary>
    internal bool IsPerspective => _definition.Projection == CameraProjection.Perspective && _fieldOfView > 0;

    /// <summary>
    /// Gets the affine map that draws the front face of a shape, in the coordinates of its box whose corner is the origin. It is exact for
    /// parallel cameras and the least-squares fit of the four projected corners for perspective ones.
    /// </summary>
    /// <param name="shape">The size of the box in points.</param>
    /// <param name="height">How far the face is raised towards the viewer in points (<c>a:sp3d@z</c>).</param>
    internal Matrix3x2 GetAffine(SizeF shape, float height = 0)
    {
        float halfWidth = Math.Max(shape.Width, LeastExtent) / 2;
        float halfHeight = Math.Max(shape.Height, LeastExtent) / 2;
        Vector2 topLeft = Project(new Vector3(-halfWidth, -halfHeight, height), shape);
        Vector2 topRight = Project(new Vector3(halfWidth, -halfHeight, height), shape);
        Vector2 bottomLeft = Project(new Vector3(-halfWidth, halfHeight, height), shape);
        Vector2 bottomRight = Project(new Vector3(halfWidth, halfHeight, height), shape);

        // The corners of a rectangle are symmetric, so the normal equations of the fit separate into these three.
        Vector2 alongX = (topRight - topLeft + (bottomRight - bottomLeft)) / (4 * halfWidth);
        Vector2 alongY = (bottomLeft - topLeft + (bottomRight - topRight)) / (4 * halfHeight);
        Vector2 centre = (topLeft + topRight + bottomLeft + bottomRight) / 4;
        var middle = new Vector2(shape.Width / 2, shape.Height / 2);
        Vector2 origin = centre + middle - (alongX * middle.X) - (alongY * middle.Y);
        return new Matrix3x2(alongX.X, alongX.Y, alongY.X, alongY.Y, origin.X, origin.Y);
    }

    private static (double Sin, double Cos) Turn(Angle angle)
    {
        double radians = angle.Degrees * Math.PI / 180;
        return (DeterministicMath.Sin(radians), DeterministicMath.Cos(radians));
    }
}
