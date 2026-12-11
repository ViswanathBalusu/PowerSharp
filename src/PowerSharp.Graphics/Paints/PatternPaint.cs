// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// A tile that repeats over the painted area (spec 03 section 4.3, FR-DLS-030, FR-DLS-036): either a sub-list drawn once per
/// tile or an image stretched over each tile. OOXML <c>pattFill</c> presets (rendered from the hatch definitions of chapter 10)
/// and EMF hatch brushes become sub-list patterns.
/// </summary>
/// <remarks>
/// <para>
/// A pattern has exactly one tile source: <see cref="TileSubList"/> or <see cref="TileImage"/> has a value and the other is
/// <see langword="null"/>. <see cref="FromSubList(SubListId, RectangleF, Matrix3x2?)"/> and
/// <see cref="FromImage(ImageId, RectangleF, Matrix3x2?)"/> create the two forms. The sub-list is drawn in tile space, where
/// <see cref="TileRect"/> is the area that one repeat covers; the image is mapped to <see cref="TileRect"/>. The tiles repeat
/// at the width and height of <see cref="TileRect"/> from its origin, and <see cref="Transform"/> maps tile space to the space of
/// the command.
/// </para>
/// <para>The paint stores only IDs, because the resource tables are not known when it is created; the builder and the decoders check that the IDs exist.</para>
/// </remarks>
public sealed class PatternPaint : Paint
{
    private PatternPaint(SubListId? tileSubList, ImageId? tileImage, RectangleF tileRect, Matrix3x2? transform)
    {
        PaintChecks.RequireRectangle(tileRect, nameof(tileRect), positiveSize: true);
        Transform = PaintChecks.ResolveTransform(transform, nameof(transform));
        TileSubList = tileSubList;
        TileImage = tileImage;
        TileRect = tileRect;
    }

    /// <summary>Gets the ID of the sub-list that is drawn once per tile, or <see langword="null"/> for an image pattern.</summary>
    public SubListId? TileSubList { get; }

    /// <summary>Gets the ID of the image that fills each tile, or <see langword="null"/> for a sub-list pattern.</summary>
    public ImageId? TileImage { get; }

    /// <summary>Gets the area of one tile, in tile space; its width and height are greater than zero.</summary>
    public RectangleF TileRect { get; }

    /// <summary>Gets the transform from tile space to the space of the command; the identity when none was given.</summary>
    public Matrix3x2 Transform { get; }

    /// <inheritdoc/>
    public override PaintKind Kind => PaintKind.Pattern;

    /// <summary>Creates a pattern whose tile is a sub-list.</summary>
    /// <param name="tile">The ID of the sub-list that is drawn once per tile.</param>
    /// <param name="tileRect">The area of one tile, in tile space; its width and height must be greater than zero.</param>
    /// <param name="transform">The transform from tile space to the space of the command, or <see langword="null"/> for the identity. It may be singular (FR-DLS-037).</param>
    /// <returns>The pattern paint.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="tile"/> has a negative index, the tile rectangle has a NaN or infinite field or a width or height that is not greater than zero,
    /// or a transform entry is NaN or infinite.
    /// </exception>
    public static PatternPaint FromSubList(SubListId tile, RectangleF tileRect, Matrix3x2? transform = null)
    {
        PaintChecks.RequireResourceIndex(tile.Index, nameof(tile));
        return new PatternPaint(tile, null, tileRect, transform);
    }

    /// <summary>Creates a pattern whose tile is an image.</summary>
    /// <param name="tile">The ID of the image that fills each tile.</param>
    /// <param name="tileRect">The area of one tile, in tile space; its width and height must be greater than zero.</param>
    /// <param name="transform">The transform from tile space to the space of the command, or <see langword="null"/> for the identity. It may be singular (FR-DLS-037).</param>
    /// <returns>The pattern paint.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="tile"/> has a negative index, the tile rectangle has a NaN or infinite field or a width or height that is not greater than zero,
    /// or a transform entry is NaN or infinite.
    /// </exception>
    public static PatternPaint FromImage(ImageId tile, RectangleF tileRect, Matrix3x2? transform = null)
    {
        PaintChecks.RequireResourceIndex(tile.Index, nameof(tile));
        return new PatternPaint(null, tile, tileRect, transform);
    }

    /// <inheritdoc/>
    public override bool Equals(Paint? other)
    {
        return other is PatternPaint paint
            && (ReferenceEquals(this, paint)
                || (Nullable.Equals(TileSubList, paint.TileSubList)
                    && Nullable.Equals(TileImage, paint.TileImage)
                    && TileRect.Equals(paint.TileRect)
                    && Transform.Equals(paint.Transform)));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(PaintKind.Pattern, TileSubList, TileImage, TileRect, Transform);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        string tile = TileSubList is { } subList
            ? string.Create(CultureInfo.InvariantCulture, $"sub-list {subList.Index}")
            : string.Create(CultureInfo.InvariantCulture, $"image {TileImage!.Value.Index}");
        return "PatternPaint " + tile + ", tile " + PaintChecks.Format(TileRect) + PaintChecks.FormatTransform(Transform);
    }
}
