// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// An image that is placed once or tiled over the painted area (spec 03 section 4.3, FR-DLS-030, FR-DLS-036): the OOXML
/// <c>blipFill</c> with a <c>tile</c> element.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TileMode"/> says whether and how the image repeats, <see cref="Alignment"/> places the first tile within the
/// painted area, and <see cref="ScaleX"/> and <see cref="ScaleY"/> scale the image relative to its natural size (1 is
/// 100 percent). <see cref="Transform"/> maps the tiling space to the space of the command. An image that fills a shape
/// without tiling (OOXML <c>stretch</c>) is not an image paint: scene construction draws it as an image command clipped to
/// the shape.
/// </para>
/// <para>The paint stores only the image ID, because the resource tables are not known when it is created; the builder and the decoders check that it exists.</para>
/// </remarks>
public sealed class ImagePaint : Paint
{
    /// <summary>Creates an image paint.</summary>
    /// <param name="image">The ID of the image resource.</param>
    /// <param name="tileMode">Whether and how the image repeats.</param>
    /// <param name="alignment">The position of the first tile within the painted area.</param>
    /// <param name="scaleX">The horizontal scale relative to the natural size of the image; greater than zero.</param>
    /// <param name="scaleY">The vertical scale relative to the natural size of the image; greater than zero.</param>
    /// <param name="transform">The transform from tiling space to the space of the command, or <see langword="null"/> for the identity. It may be singular (FR-DLS-037).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="image"/> has a negative index, a scale is not a finite number greater than zero, a transform entry is NaN or infinite,
    /// or an enumeration value is not defined.
    /// </exception>
    public ImagePaint(
        ImageId image,
        ImageTileMode tileMode = ImageTileMode.None,
        ImageAlignment alignment = ImageAlignment.TopLeft,
        float scaleX = 1f,
        float scaleY = 1f,
        Matrix3x2? transform = null)
    {
        PaintChecks.RequireResourceIndex(image.Index, nameof(image));
        PaintChecks.RequireDefined(tileMode, nameof(tileMode));
        PaintChecks.RequireDefined(alignment, nameof(alignment));
        PaintChecks.RequirePositive(scaleX, nameof(scaleX));
        PaintChecks.RequirePositive(scaleY, nameof(scaleY));
        Transform = PaintChecks.ResolveTransform(transform, nameof(transform));
        Image = image;
        TileMode = tileMode;
        Alignment = alignment;
        ScaleX = scaleX;
        ScaleY = scaleY;
    }

    /// <summary>Gets the ID of the image resource.</summary>
    public ImageId Image { get; }

    /// <summary>Gets whether and how the image repeats.</summary>
    public ImageTileMode TileMode { get; }

    /// <summary>Gets the position of the first tile within the painted area.</summary>
    public ImageAlignment Alignment { get; }

    /// <summary>Gets the horizontal scale relative to the natural size of the image; 1 is 100 percent.</summary>
    public float ScaleX { get; }

    /// <summary>Gets the vertical scale relative to the natural size of the image; 1 is 100 percent.</summary>
    public float ScaleY { get; }

    /// <summary>Gets the transform from tiling space to the space of the command; the identity when none was given.</summary>
    public Matrix3x2 Transform { get; }

    /// <inheritdoc/>
    public override PaintKind Kind => PaintKind.Image;

    /// <inheritdoc/>
    public override bool Equals(Paint? other)
    {
        return other is ImagePaint paint
            && (ReferenceEquals(this, paint)
                || (Image.Equals(paint.Image)
                    && TileMode == paint.TileMode
                    && Alignment == paint.Alignment
                    && ScaleX.Equals(paint.ScaleX)
                    && ScaleY.Equals(paint.ScaleY)
                    && Transform.Equals(paint.Transform)));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(PaintKind.Image, Image, TileMode, Alignment, ScaleX, ScaleY, Transform);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"ImagePaint image {Image.Index}, {TileMode}, {Alignment}, scale ({ScaleX}, {ScaleY}){PaintChecks.FormatTransform(Transform)}");
    }
}
