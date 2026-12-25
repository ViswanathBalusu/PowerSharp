// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>The box of a paint and the matrix that brings it into the space of the drawing command.</summary>
/// <param name="Box">The box in the space of the paint.</param>
/// <param name="Transform">The matrix from the space of the paint to the space of the command.</param>
internal readonly record struct PaintFrame(RectangleF Box, Matrix3x2 Transform);

/// <summary>Where a fill lies on the page, and whether it turns with its shape (<c>rotWithShape</c>, FR-SCN-095).</summary>
/// <param name="Size">The size of the fill box: the local box of the shape, of the group for a group fill, or the page.</param>
/// <param name="BoxToPage">The matrix from the fill box to the page.</param>
/// <param name="CommandToPage">The matrix from the space of the drawing commands to the page.</param>
internal readonly record struct FillRotation(SizeF Size, Matrix3x2 BoxToPage, Matrix3x2 CommandToPage)
{
    /// <summary>
    /// Gets the outline that is filled, in the space of the fill box, when the paint spans its bounds instead of the box: PowerPoint lays a gradient out
    /// in the bounds of the filled paths of a shape, which can be smaller or larger than its box.
    /// </summary>
    internal Path? Outline { get; init; }

    /// <summary>Gets the placement of the fill of a shape that is drawn in its local box.</summary>
    internal static FillRotation Of(ElementContext element)
    {
        return new FillRotation(element.Size, element.Transform, element.Transform);
    }

    /// <summary>Gets the box of a paint.</summary>
    /// <param name="rotateWithShape">
    /// <see langword="true"/> to turn and mirror the paint with the shape. Otherwise the paint is upright on the page and its box is the upright
    /// rectangle around the placed fill box, as in PowerPoint.
    /// </param>
    internal PaintFrame GetFrame(bool rotateWithShape)
    {
        RectangleF box = Outline is { IsEmpty: false } outline ? outline.Bounds : new RectangleF(0, 0, Size.Width, Size.Height);
        bool isUpright = BoxToPage is { M11: 1, M12: 0, M21: 0, M22: 1 };
        if (rotateWithShape || isUpright)
        {
            return new PaintFrame(box, BoxToPage == CommandToPage ? Matrix3x2.Identity : BoxToPage * PageToCommand());
        }

        if (Outline is { IsEmpty: false } turned)
        {
            return new PaintFrame(PathTransform.Transform(turned, BoxToPage).Bounds, PageToCommand());
        }

        // The half extents of the rotated box give the rectangle around it.
        var center = Vector2.Transform(new Vector2(Size.Width / 2, Size.Height / 2), BoxToPage);
        float width = (Math.Abs(BoxToPage.M11) * Size.Width) + (Math.Abs(BoxToPage.M21) * Size.Height);
        float height = (Math.Abs(BoxToPage.M12) * Size.Width) + (Math.Abs(BoxToPage.M22) * Size.Height);
        return new PaintFrame(new RectangleF(center.X - (width / 2), center.Y - (height / 2), width, height), PageToCommand());
    }

    private Matrix3x2 PageToCommand()
    {
        // The matrix of a shape only turns, mirrors and moves, so the inverse exists.
        return Matrix3x2.Invert(CommandToPage, out Matrix3x2 inverse) ? inverse : Matrix3x2.Identity;
    }
}
