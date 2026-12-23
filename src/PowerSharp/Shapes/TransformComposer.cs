// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// Supplies the resolved transform components that <see cref="TransformComposer"/> composes: the effective frame of every shape
/// (FR-SHP-051) and the child coordinate space of every group (<c>a:chOff</c> and <c>a:chExt</c>).
/// </summary>
internal interface IShapeFrameSource
{
    /// <summary>Gets the effective frame of a shape, in the coordinate space of its parent (the slide or the group's child space).</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The frame with every component resolved.</returns>
    ShapeFrame GetFrame(Shape shape);

    /// <summary>Gets the child coordinate space of a group: <c>a:chOff</c> as the position and <c>a:chExt</c> as the size.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The child space; a zero width or height is repaired by the composer with PS0904.</returns>
    Rect2D GetChildSpace(GroupShape group);
}

/// <summary>
/// Composes the local-to-slide transforms of shapes through their groups (spec 09 section 6.2, FR-SHP-053, FR-SHP-054,
/// FR-SHP-055).
/// </summary>
/// <remarks>
/// <para>
/// For a frame <c>(x, y, w, h, θ, fh, fv)</c> the rigid placement of a box of size <c>(w, h)</c> is
/// <c>P = T(−w/2, −h/2) · F · R(θ) · T(c)</c> with <c>F = diag(fh ? −1 : 1, fv ? −1 : 1)</c>, the clockwise rotation
/// <c>R(θ) = [[cos θ, sin θ], [−sin θ, cos θ]]</c> and the center <c>c = (x + w/2, y + h/2)</c>: flip about the center, rotate
/// about the center, translate.
/// </para>
/// <para>
/// A top-level shape has the local box <c>(0..w, 0..h)</c> and the matrix <c>P(frame)</c>. A child of a group G whose local box is
/// <c>(0..W, 0..H)</c> and whose child space is <c>(cx₀, cy₀, cW, cH)</c> is first mapped into G's local coordinates with
/// <c>sx = W/cW</c> and <c>sy = H/cH</c>: <c>L = ((x − cx₀)·sx, (y − cy₀)·sy, w·sx, h·sy, θ, fh, fv)</c>. Its local box is
/// <c>(0..w·sx, 0..h·sy)</c> and its matrix is <c>P(L) · M_G</c>. A nested group uses its scaled local box as <c>W, H</c> for
/// its own children, so scales multiply down the tree while every matrix stays rigid. A zero <c>cW</c> or <c>cH</c> uses scale 1
/// on that axis and reports PS0904 (FR-SHP-055).
/// </para>
/// <para>
/// A child that lies on its side swaps the scales for its size: <c>w·sy</c> and <c>h·sx</c> about the same scaled center (<see cref="SwapsScales"/>).
/// </para>
/// <para>
/// The frame of a shape whose kind is not rendered with rotation and flips (<see cref="RotationSupport"/>) is placed without them.
/// </para>
/// <para>
/// All arithmetic is in double precision in a fixed order; the sine and cosine come from <see cref="Angle.SinCos"/>, exact for
/// every multiple of 90 degrees, so quarter-turn placements contain only 0, 1 and −1 in their linear part.
/// </para>
/// </remarks>
internal static class TransformComposer
{
    /// <summary>
    /// Gets the transform from the local box of a shape to slide coordinates, composed through all of its ancestor groups
    /// (FR-SHP-053). A detached shape, or one that is a direct child of its tree, is placed by its own frame.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <param name="frames">The source of the effective frames and group child spaces.</param>
    /// <param name="reporter">The reporter that receives PS0904 for each group with a zero child extent, or <see langword="null"/>.</param>
    /// <returns>The rigid local-to-slide transform and the scaled local box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> or <paramref name="frames"/> is <see langword="null"/>.</exception>
    public static ShapeTransform GetLocalToSlideTransform(Shape shape, IShapeFrameSource frames, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(frames);

        GroupShape? parent = shape.ParentGroup;
        if (parent is null)
        {
            return Place(RotationSupport.GetRenderedFrame(shape, frames.GetFrame(shape)));
        }

        // The chain of groups from the outermost one down to the parent of the shape.
        var groups = new List<GroupShape>();
        for (GroupShape? group = parent; group is not null; group = group.ParentGroup)
        {
            groups.Add(group);
        }

        ShapeTransform transform = Place(frames.GetFrame(groups[^1]));
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            GroupShape group = groups[i];
            Shape child = i > 0 ? groups[i - 1] : shape;
            transform = PlaceChild(transform, frames.GetChildSpace(group), RotationSupport.GetRenderedFrame(child, frames.GetFrame(child)), group, reporter);
        }

        return transform;
    }

    /// <summary>Places a shape that no group contains: its local box is its frame's extent and its matrix is <c>P(frame)</c> (section 6.2 step 1).</summary>
    /// <param name="frame">The effective frame of the shape, in slide coordinates.</param>
    /// <returns>The rigid local-to-slide transform.</returns>
    public static ShapeTransform Place(ShapeFrame frame)
    {
        return Placement(
            frame.X.Emu,
            frame.Y.Emu,
            frame.Width.Emu,
            frame.Height.Emu,
            frame.Rotation,
            frame.FlipHorizontal,
            frame.FlipVertical);
    }

    /// <summary>
    /// Places a child of a group (section 6.2 steps 2 and 3): scales the child's offset and extent from the group's child space
    /// into the group's local box, places the scaled frame rigidly and composes it with the group's transform.
    /// </summary>
    /// <param name="groupTransform">The local-to-slide transform of the group, whose local box gives <c>W</c> and <c>H</c>.</param>
    /// <param name="childSpace">The child space of the group: <c>a:chOff</c> as the position and <c>a:chExt</c> as the size.</param>
    /// <param name="childFrame">The effective frame of the child, in the group's child space.</param>
    /// <param name="group">The group, named in PS0904; <see langword="null"/> when there is none to name.</param>
    /// <param name="reporter">The reporter that receives PS0904 when a child extent is zero, or <see langword="null"/>.</param>
    /// <returns>The rigid local-to-slide transform of the child with its scaled local box.</returns>
    public static ShapeTransform PlaceChild(
        in ShapeTransform groupTransform,
        Rect2D childSpace,
        ShapeFrame childFrame,
        GroupShape? group,
        DiagnosticsReporter? reporter)
    {
        long childWidth = childSpace.Width.Emu;
        long childHeight = childSpace.Height.Emu;
        double scaleX = childWidth == 0 ? 1.0 : groupTransform.LocalWidth / childWidth;
        double scaleY = childHeight == 0 ? 1.0 : groupTransform.LocalHeight / childHeight;
        if (childWidth == 0 || childHeight == 0)
        {
            ReportZeroChildExtent(group, reporter);
        }

        double x = (childFrame.X.Emu - (double)childSpace.X.Emu) * scaleX;
        double y = (childFrame.Y.Emu - (double)childSpace.Y.Emu) * scaleY;
        double width = childFrame.Width.Emu * scaleX;
        double height = childFrame.Height.Emu * scaleY;
        if (scaleX != scaleY && SwapsScales(childFrame.Rotation, childFrame.FlipHorizontal, childFrame.FlipVertical))
        {
            // The center stays where the scales of the group put it.
            double centerX = x + (width / 2.0);
            double centerY = y + (height / 2.0);
            width = childFrame.Width.Emu * scaleY;
            height = childFrame.Height.Emu * scaleX;
            x = centerX - (width / 2.0);
            y = centerY - (height / 2.0);
        }

        ShapeTransform local = Placement(x, y, width, height, childFrame.Rotation, childFrame.FlipHorizontal, childFrame.FlipVertical);
        return local.Then(groupTransform);
    }

    /// <summary>
    /// Tells whether the width of a child follows the vertical scale of its group and the height the horizontal one: when the child lies on its side,
    /// turned by at least 45 and less than 135 degrees, or by half a turn more. One flip reverses the direction of the angle. Measured in PowerPoint.
    /// </summary>
    /// <param name="rotation">The rotation of the child in its group.</param>
    /// <param name="flipHorizontal">Whether the child is flipped horizontally.</param>
    /// <param name="flipVertical">Whether the child is flipped vertically.</param>
    /// <returns><see langword="true"/> when the scales change places.</returns>
    public static bool SwapsScales(Angle rotation, bool flipHorizontal, bool flipVertical)
    {
        const int Degree = Angle.UnitsPerDegree;
        int angle = rotation.Normalize().Units;
        if (flipHorizontal != flipVertical)
        {
            angle = (360 * Degree) - angle;
        }

        return angle % (180 * Degree) is >= 45 * Degree and < 135 * Degree;
    }

    /// <summary>Builds <c>P(frame)</c> for a frame given in doubles.</summary>
    private static ShapeTransform Placement(double x, double y, double width, double height, Angle rotation, bool flipHorizontal, bool flipVertical)
    {
        (double sin, double cos) = rotation.SinCos();
        double fx = flipHorizontal ? -1.0 : 1.0;
        double fy = flipVertical ? -1.0 : 1.0;

        // F · R(θ): the rows of R scaled by the flips.
        double m11 = fx * cos;
        double m12 = fx * sin;
        double m21 = fy * (0.0 - sin);
        double m22 = fy * cos;

        // T(−w/2, −h/2) · (F · R) · T(c): the local origin is the corner (−w/2, −h/2) relative to the center.
        double halfWidth = width / 2.0;
        double halfHeight = height / 2.0;
        double centerX = x + halfWidth;
        double centerY = y + halfHeight;
        double m31 = centerX - ((halfWidth * m11) + (halfHeight * m21));
        double m32 = centerY - ((halfWidth * m12) + (halfHeight * m22));
        return new ShapeTransform(m11, m12, m21, m22, m31, m32, width, height);
    }

    private static void ReportZeroChildExtent(GroupShape? group, DiagnosticsReporter? reporter)
    {
        if (reporter is null || !reporter.IsEnabled(DiagnosticDescriptors.ZeroChildExtentInGroupTransform))
        {
            return;
        }

        string? elementRef = group is null ? null : HyperlinkQuery.FormatRef(group);
        string? key = group is null ? null : "PS0904:" + (elementRef ?? group.DiagnosticName);
        reporter.Report(DiagnosticDescriptors.ZeroChildExtentInGroupTransform, deduplicationKey: key, elementRef: elementRef);
    }
}
