// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Shapes;

/// <summary>
/// Where a shape is on its page: its center, size, rotation and flips after all of its groups. It can be expressed as the frame of a child of any parent, which is how a shape changes its parent without
/// moving on the page (spec 09 section 6.11, FR-SHP-203, FR-SHP-259).
/// </summary>
/// <remarks>
/// A shape in a group is flipped and turned by the group: with an even number of flips of the group its rotation adds to that of the group, and with one flip it subtracts, because <c>R(θ)·F = F·R(−θ)</c>
/// for a flip along one axis. The angles are whole units, so they stay exact through any number of groups. The center goes through the page rather than through the space of the outer parent, as the formula of
/// section 6.11 does; both agree unless an outer group scales its axes differently, where only this one keeps the picture.
/// </remarks>
internal readonly record struct ShapePose(double CenterX, double CenterY, double Width, double Height, Angle Rotation, bool FlipHorizontal, bool FlipVertical)
{
    /// <summary>Measures a shape on its page.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The pose.</returns>
    public static ShapePose Of(Shape shape)
    {
        ShapeTransform transform = shape.GetLocalToSlideTransform();
        (double x, double y) = transform.TransformPoint(transform.LocalWidth / 2.0, transform.LocalHeight / 2.0);
        (Angle rotation, bool flipHorizontal, bool flipVertical) = Orientation(shape);
        return new ShapePose(x, y, transform.LocalWidth, transform.LocalHeight, rotation, flipHorizontal, flipVertical);
    }

    /// <summary>Gets the frame that gives a child of a parent this pose.</summary>
    /// <param name="parent">The group, or <see langword="null"/> for the page.</param>
    /// <param name="frames">The source of the frames, or <see langword="null"/> for the cached effective frames, which are those before the open change batch.</param>
    /// <returns>The frame in the coordinates of the children of the parent, rounded to EMU.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame is outside the coordinates of the format.</exception>
    public ShapeFrame ToFrameIn(GroupShape? parent, IShapeFrameSource? frames = null)
    {
        if (parent is null)
        {
            return Create(CenterX, CenterY, Width, Height, Rotation, FlipHorizontal, FlipVertical);
        }

        ShapeTransform group = frames is null ? parent.GetLocalToSlideTransform() : TransformComposer.GetLocalToSlideTransform(parent, frames);
        Rect2D space = EffectiveFrameResolver.Default.GetChildSpace(parent);
        double scaleX = Scale(group.LocalWidth, space.Width);
        double scaleY = Scale(group.LocalHeight, space.Height);

        // The matrix of a group is rigid, so its inverse is its transpose.
        double x = CenterX - group.M31;
        double y = CenterY - group.M32;
        double localX = (x * group.M11) + (y * group.M12);
        double localY = (x * group.M21) + (y * group.M22);
        (Angle turned, bool flippedHorizontal, bool flippedVertical) = Orientation(parent, frames);
        Angle rotation = flippedHorizontal != flippedVertical ? turned - Rotation : Rotation - turned;
        bool flipHorizontal = FlipHorizontal ^ flippedHorizontal;
        bool flipVertical = FlipVertical ^ flippedVertical;
        bool swaps = TransformComposer.SwapsScales(rotation, flipHorizontal, flipVertical);
        return Create(
            (localX / scaleX) + space.X.Emu,
            (localY / scaleY) + space.Y.Emu,
            Width / (swaps ? scaleY : scaleX),
            Height / (swaps ? scaleX : scaleY),
            rotation,
            flipHorizontal,
            flipVertical);
    }

    /// <summary>Gets the scale of the children of a group along one axis.</summary>
    /// <param name="local">The size of the group on the page.</param>
    /// <param name="space">The size of its child space.</param>
    /// <returns>The scale; 1 when the child space has no size (FR-SHP-055), and when the group has none, which no child could show.</returns>
    public static double Scale(double local, Length space)
    {
        return space.Emu == 0 || local == 0.0 ? 1.0 : local / space.Emu;
    }

    private static ShapeFrame Create(double centerX, double centerY, double width, double height, Angle rotation, bool flipHorizontal, bool flipVertical)
    {
        return new ShapeFrame(
            Round(centerX - (width / 2.0)),
            Round(centerY - (height / 2.0)),
            Round(width),
            Round(height),
            rotation,
            flipHorizontal,
            flipVertical);
    }

    private static Length Round(double value)
    {
        return new Length((long)Math.Round(value, MidpointRounding.AwayFromZero));
    }

    // From the outermost group to the shape.
    private static (Angle Rotation, bool FlipHorizontal, bool FlipVertical) Orientation(Shape shape, IShapeFrameSource? frames = null)
    {
        var chain = new Stack<Shape>();
        for (Shape? node = shape; node is not null; node = node.ParentGroup)
        {
            chain.Push(node);
        }

        Angle rotation = Angle.Zero;
        bool flipHorizontal = false;
        bool flipVertical = false;
        while (chain.TryPop(out Shape? node))
        {
            ShapeFrame frame = frames?.GetFrame(node) ?? node.GetEffectiveFrame().Value;
            rotation = (flipHorizontal != flipVertical ? rotation - frame.Rotation : rotation + frame.Rotation).Normalize();
            flipHorizontal ^= frame.FlipHorizontal;
            flipVertical ^= frame.FlipVertical;
        }

        return (rotation, flipHorizontal, flipVertical);
    }
}
