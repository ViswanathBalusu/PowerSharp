// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Places groups and shapes (spec 24 section 6.2). Both methods of one source fit together: they decide which space the children of a group are in.</summary>
internal interface IGroupTransformSource
{
    /// <summary>Gets the matrix that is pushed around the children of a group; identity pushes nothing.</summary>
    Matrix3x2 GetGroupTransform(GroupShape group);

    /// <summary>Gets the matrix, in points, from the local box of a shape to the space that the groups around it leave.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="size">The size of the local box in points; its corner is the origin.</param>
    Matrix3x2 GetShapeTransform(Shape shape, out SizeF size);
}

/// <summary>
/// Places every shape directly on the slide: the transforms of the groups are part of the transform of the shape, and the scale of a group
/// changes the box of the shape instead of its line widths and text (<see cref="Shape.GetLocalToSlideTransform"/>).
/// </summary>
internal sealed class SlideSpaceTransforms : IGroupTransformSource
{
    private const double EmuPerPoint = Length.EmuPerPoint;

    internal static SlideSpaceTransforms Instance { get; } = new();

    /// <inheritdoc/>
    public Matrix3x2 GetGroupTransform(GroupShape group)
    {
        return Matrix3x2.Identity;
    }

    /// <inheritdoc/>
    public Matrix3x2 GetShapeTransform(Shape shape, out SizeF size)
    {
        return ToPoints(shape.GetLocalToSlideTransform(), out size);
    }

    /// <summary>Gets the matrix and the size, in points, of a transform.</summary>
    internal static Matrix3x2 ToPoints(in ShapeTransform transform, out SizeF size)
    {
        size = new SizeF((float)(transform.LocalWidth / EmuPerPoint), (float)(transform.LocalHeight / EmuPerPoint));
        return new Matrix3x2(
            (float)transform.M11,
            (float)transform.M12,
            (float)transform.M21,
            (float)transform.M22,
            (float)(transform.M31 / EmuPerPoint),
            (float)(transform.M32 / EmuPerPoint));
    }
}
