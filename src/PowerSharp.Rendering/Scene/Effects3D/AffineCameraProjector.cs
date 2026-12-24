// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Applies the camera of the 3D formatting of a shape to everything that the shape draws, its text and its two-dimensional effects included
/// (FR-SCN-185, FR-SCN-187, spec 24 section 6.8.1).
/// </summary>
/// <remarks>
/// The view is a matrix that follows the matrix of the shape, so that the parts of the shape are drawn as those of any other. The shape is mirrored first, then seen
/// by the camera, and turned in the plane of the slide last, as the light rig turns with a shape but stays when it is flipped (spec 10 section 6.15).
/// </remarks>
internal static class AffineCameraProjector
{
    // A camera that looks straight at the shape leaves it as it is; the rotations of files are rounded.
    private const float Tolerance = 1e-5f;

    /// <summary>Gets what the camera of a shape makes of the place of the shape.</summary>
    /// <param name="shape">The shape, whose flips count.</param>
    /// <param name="format">Its formatting.</param>
    /// <param name="transform">The matrix from the box of the shape to the page.</param>
    /// <param name="size">The size of the box in points.</param>
    /// <returns>A matrix from the page to the page, or <see langword="null"/> when the shape has no camera or one that changes nothing.</returns>
    internal static Matrix3x2? GetProjection(Shape shape, EffectiveShapeFormat format, Matrix3x2 transform, SizeF size)
    {
        if (format.Scene3D.Value is not { } scene || IsPlain(scene.Camera))
        {
            return null;
        }

        float height = format.Shape3D.Value?.Z is { } z ? (float)z.ToPoints() : 0;
        Matrix3x2 view = CameraTransform.Create(scene.Camera).GetAffine(size, height);
        ShapeFrame? frame = shape.GetEffectiveFrame().Value;
        var mirror = new Matrix3x2(1, 0, 0, 1, 0, 0);
        if (frame?.FlipHorizontal == true)
        {
            mirror *= new Matrix3x2(-1, 0, 0, 1, size.Width, 0);
        }

        if (frame?.FlipVertical == true)
        {
            mirror *= new Matrix3x2(1, 0, 0, -1, 0, size.Height);
        }

        if (IsIdentity(view, size) || !Matrix3x2.Invert(transform, out Matrix3x2 toBox))
        {
            return null;
        }

        return toBox * mirror * view * mirror * transform;
    }

    /// <summary>
    /// Gets where the back of an extruded shape is seen, as the way there from its front in the space of the shape, before the camera projects it. For a perspective camera it is that of the
    /// middle of the shape.
    /// </summary>
    /// <param name="shape">The shape, whose flips count.</param>
    /// <param name="format">Its formatting.</param>
    /// <param name="size">The size of the box in points.</param>
    /// <returns><see langword="null"/> when there is no extrusion, when the front hides it, or when the camera does not see the front.</returns>
    internal static Vector2? GetDepth(Shape shape, EffectiveShapeFormat format, SizeF size)
    {
        // The share of its area that the front keeps in the view; below it the sides would have to become endless in the space of the shape.
        const float LeastShare = 0.01f;
        const float LeastDepth = 0.01f;
        if (format.Scene3D.Value is not { } scene || format.Shape3D.Value is not { ExtrusionHeight: { Emu: > 0 } extrusion } body)
        {
            return null;
        }

        float height = body.Z is { } z ? (float)z.ToPoints() : 0;
        var camera = CameraTransform.Create(scene.Camera);
        Matrix3x2 view = camera.GetAffine(size, height);
        float share = view.GetDeterminant();
        if (!(share > LeastShare * camera.Zoom * camera.Zoom) || !Matrix3x2.Invert(view, out Matrix3x2 back))
        {
            return null;
        }

        Vector2 seen = camera.Project(new Vector3(0, 0, height - (float)extrusion.ToPoints()), size) - camera.Project(new Vector3(0, 0, height), size);
        var depth = Vector2.TransformNormal(seen, back);
        ShapeFrame? frame = shape.GetEffectiveFrame().Value;
        depth *= new Vector2(frame?.FlipHorizontal == true ? -1 : 1, frame?.FlipVertical == true ? -1 : 1);
        return depth.Length() > LeastDepth ? depth : null;
    }

    /// <summary>Tells whether the view of a camera is only fitted, because lines that are parallel in it are not on the slide.</summary>
    internal static bool IsFitted(Camera3D camera)
    {
        return !IsPlain(camera) && CameraTransform.Create(camera).IsPerspective;
    }

    /// <summary>Gets the box around what a rectangle becomes.</summary>
    internal static RectangleF Project(RectangleF box, Matrix3x2 projection)
    {
        var a = Vector2.Transform(new Vector2(box.Left, box.Top), projection);
        var b = Vector2.Transform(new Vector2(box.Right, box.Top), projection);
        var c = Vector2.Transform(new Vector2(box.Left, box.Bottom), projection);
        var d = Vector2.Transform(new Vector2(box.Right, box.Bottom), projection);
        var least = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        var most = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        return RectangleF.FromEdges(least.X, least.Y, most.X, most.Y);
    }

    /// <summary>Tells whether a camera is that of nearly every theme and new shape, which changes nothing.</summary>
    internal static bool IsPlain(Camera3D camera)
    {
        return camera.Preset is PresetCamera.OrthographicFront or PresetCamera.Unknown
            && (camera.Rotation is not { } rotation || rotation == default)
            && (camera.Zoom is not { } zoom || zoom.Units == Primitives.Ratio.UnitsPerWhole);
    }

    private static bool IsIdentity(Matrix3x2 view, SizeF size)
    {
        float move = Tolerance * Math.Max(Math.Max(size.Width, size.Height), 1);
        return Math.Abs(view.M11 - 1) < Tolerance && Math.Abs(view.M12) < Tolerance && Math.Abs(view.M21) < Tolerance && Math.Abs(view.M22 - 1) < Tolerance
            && Math.Abs(view.M31) < move && Math.Abs(view.M32) < move;
    }
}
