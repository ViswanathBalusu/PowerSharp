// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Animation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;

namespace PowerSharp.Rendering.Scene;

/// <content>Where a target goes (RR-ANI-003, RR-ANI-010).</content>
internal sealed partial class AnimatedSceneBuilder
{
    /// <summary>
    /// Gets the matrix on the slide that a state adds to the declared place: the scale along the edges of the slide, also for a shape that is turned as declared, then the rotation, both about the center, then the motion, which is given in parts
    /// of the slide. That the scale does not turn with the shape is measured in PowerPoint.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="center">The center of the target on the slide.</param>
    private Matrix3x2 GetMotion(AnimatedState state, Vector2 center)
    {
        (double scaleX, double scaleY) = GetModelScale(state);
        scaleX *= state.ScaleX;
        scaleY *= state.ScaleY;
        double offsetX = state.Offset.X * _slide.Width;
        double offsetY = state.Offset.Y * _slide.Height;
        double degrees = state.Rotation.Degrees;
        if (scaleX == 1 && scaleY == 1 && offsetX == 0 && offsetY == 0 && degrees == 0)
        {
            return Matrix3x2.Identity;
        }

        (double sin, double cos) = DeterministicMath.SinCos(degrees * Math.PI / 180);
        double m11 = scaleX * cos;
        double m12 = scaleX * sin;
        double m21 = -scaleY * sin;
        double m22 = scaleY * cos;
        return new Matrix3x2(
            (float)m11,
            (float)m12,
            (float)m21,
            (float)m22,
            (float)(center.X + offsetX - (center.X * m11) - (center.Y * m21)),
            (float)(center.Y + offsetY - (center.X * m12) - (center.Y * m22)));
    }

    /// <summary>Gets the bounds of an element where the animations put it.</summary>
    internal VisualBounds Move(VisualBounds bounds)
    {
        return _place.IsIdentity
            ? bounds
            : new VisualBounds(Move(bounds.Geometry), Move(bounds.Visual), bounds.Outline is { } outline ? PathTransform.Transform(outline, _place) : null);
    }

    private RectangleF Move(RectangleF bounds)
    {
        return bounds.IsFinite ? PathTransform.Transform(TransitionFrame.Rectangle(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom), _place).Bounds : bounds;
    }
}
