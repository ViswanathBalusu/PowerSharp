// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The scene in which the shapes of a SmartArt diagram stand together (RR-SMA-014, FR-SMA-114): one camera looks at the middle of the frame, and the lights stay where they are when a shape is turned.
/// </summary>
/// <param name="frame">The frame of the diagram.</param>
/// <param name="scene">The scene that its quick style gives all shapes.</param>
internal sealed class DiagramScene(ElementContext frame, Scene3D scene)
{
    /// <summary>Gets the camera and the lights.</summary>
    internal Scene3D Scene => scene;

    /// <summary>Gets what the camera makes of the place of a shape, a matrix from the page to the page, or <see langword="null"/> when it changes nothing.</summary>
    /// <param name="z">How far the shape is raised towards the viewer.</param>
    internal Matrix3x2? GetProjection(Length? z)
    {
        return AffineCameraProjector.GetProjection(frame.Shape, scene, z, frame.Transform, frame.Size);
    }

    /// <summary>Gets the way from the front of a shape to the back of its extrusion on the page, before the camera projects it.</summary>
    /// <param name="body">The 3D format of the shape.</param>
    /// <param name="transform">The matrix from the box of the shape to the page.</param>
    /// <param name="size">The size of the box in points.</param>
    /// <returns><see langword="null"/> when no sides are seen.</returns>
    internal Vector2? GetDepth(Shape3D? body, Matrix3x2 transform, SizeF size)
    {
        Matrix3x2 toPage = GetUpright();
        if (!Matrix3x2.Invert(toPage, out Matrix3x2 toBox))
        {
            return null;
        }

        var middle = Vector2.Transform(new Vector2(size.Width / 2, size.Height / 2), transform * toBox);
        return AffineCameraProjector.GetDepth(scene, body, frame.Size, middle - new Vector2(frame.Size.Width / 2, frame.Size.Height / 2)) is { } depth ? Vector2.TransformNormal(depth, toPage) : null;
    }

    /// <summary>Gets how far a shape is turned in the scene, clockwise in radians.</summary>
    /// <param name="upright">The matrix from the box of the shape, without its flips, to the page.</param>
    internal double GetTurn(Matrix3x2 upright)
    {
        if (!Matrix3x2.Invert(GetUpright(), out Matrix3x2 toBox))
        {
            return 0;
        }

        // The matrix has single precision; rounding keeps the light on a shape that is not turned as it is.
        var along = Vector2.TransformNormal(Vector2.UnitX, upright * toBox);
        return Math.Round(DeterministicMath.Atan2(along.Y, along.X), 5);
    }

    private Matrix3x2 GetUpright()
    {
        return AffineCameraProjector.GetMirror(frame.Shape, frame.Size) * frame.Transform;
    }
}
