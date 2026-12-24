// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Reuse;

/// <summary>Where a content stream is on the page.</summary>
/// <param name="ToPage">The matrix from the space in which the stream starts to the page, in points.</param>
/// <param name="IsShared">Whether the stream may be drawn in more than one place, so that nothing in it may be left out because it is beside the page.</param>
internal readonly record struct StreamPlacement(PdfMatrix ToPage, bool IsShared)
{
    /// <summary>Gets the placement of content whose place on the page is not known: at the size of the page.</summary>
    public static StreamPlacement Unknown => new(PdfMatrix.Identity, IsShared: true);

    /// <summary>Gets the size in points of one unit of the page, whose size the display list gives in units (FR-PDF-013).</summary>
    public float UserUnit { get; init; } = 1f;

    /// <summary>Gets the area of the page in the space of a matrix of the stream.</summary>
    /// <param name="pageSize">The size of the page in its units.</param>
    /// <param name="current">The matrix from that space to the space in which the stream starts.</param>
    /// <returns>The bounds of the area, or <see langword="null"/> when the stream may be drawn elsewhere too or the matrix has no inverse.</returns>
    public RectangleF? GetVisible(SizeF pageSize, in PdfMatrix current)
    {
        return !IsShared && Matrix3x2.Invert(current.Then(ToPage).ToMatrix3x2(), out Matrix3x2 toLocal)
            ? Affine.TransformBounds(new RectangleF(0f, 0f, pageSize.Width * UserUnit, pageSize.Height * UserUnit), toLocal)
            : null;
    }

    /// <summary>Gets the placement of a stream that is drawn from this one.</summary>
    /// <param name="matrix">The matrix from the space of the inner stream to the space in which this one starts.</param>
    /// <param name="isShared">Whether the inner stream may be drawn again elsewhere.</param>
    public StreamPlacement Inside(in PdfMatrix matrix, bool isShared)
    {
        return new StreamPlacement(matrix.Then(ToPage), IsShared || isShared) { UserUnit = UserUnit };
    }
}

/// <summary>
/// Draws fills and strokes whose pattern is over the <see cref="PatternLimits"/> (spec 27 FR-PDF-134), and strokes with too many dashes for a file, as raster islands. A fill keeps its
/// outline: the island is a rectangle in the clip of the path.
/// </summary>
/// <remarks>
/// A shared sub-list is measured where it is drawn first, because its content is written once. The island of content that may be drawn again
/// covers all of the path; other islands stop at the edge of the page.
/// </remarks>
/// <param name="islands">The writer of the islands.</param>
/// <param name="limits">The limits of the document.</param>
/// <param name="dpi">The resolution per inch of the page.</param>
internal sealed class PatternIslandWriter(RasterIslandWriter islands, PatternLimits limits, float dpi)
{
    // The smallest side of a tile that the real numbers of the file, which have four decimals, can hold.
    private const float MinimumTileSide = 1e-4f;

    /// <summary>Tells whether a fill or stroke with a pattern is over a limit, and reports it.</summary>
    /// <param name="tile">The tile in the space of the paint.</param>
    /// <param name="tileToCommand">The transform of the paint.</param>
    /// <param name="path">The path.</param>
    /// <param name="style">The stroke, or <see langword="null"/> for a fill.</param>
    /// <param name="toPage">The matrix from the space of the path to the page, in points.</param>
    public bool IsOver(RectangleF tile, in Matrix3x2 tileToCommand, Path path, StrokeStyle? style, in PdfMatrix toPage)
    {
        PatternLimitCheck check = limits.Check(tile, tileToCommand, toPage.ToMatrix3x2(), GetCover(path, style));
        return !check.IsWithin || tile.Width < MinimumTileSide || tile.Height < MinimumTileSide;
    }

    /// <summary>Draws a fill or stroke as pixels.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="page">The page that holds the resources of the paint.</param>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">The fill rule of a fill.</param>
    /// <param name="style">The stroke, or <see langword="null"/> for a fill.</param>
    /// <param name="paint">The paint.</param>
    /// <param name="opacity">The opacity of the layer around it.</param>
    /// <param name="placement">Where the content stream is.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns><see langword="false"/> when the graphics states nest too deeply for the profile.</returns>
    public bool TryDraw(
        PdfContentWriter content,
        DisplayList page,
        Path path,
        FillRule fillRule,
        StrokeStyle? style,
        Paint paint,
        float opacity,
        in StreamPlacement placement,
        PdfResourceScope resources,
        CancellationToken ct)
    {
        var toPage = content.CurrentTransform.Then(placement.ToPage).ToMatrix3x2();
        float scale = MathF.Max(MathF.Sqrt((toPage.M11 * toPage.M11) + (toPage.M12 * toPage.M12)), MathF.Sqrt((toPage.M21 * toPage.M21) + (toPage.M22 * toPage.M22)));
        if (!(scale > 0f && float.IsFinite(scale)) || toPage.GetDeterminant() == 0f)
        {
            return true;
        }

        RectangleF cover = GetCover(path, style);
        RectangleF box = cover;

        // Two pixels more, so that the edge of the island is not the edge of the shape; a hairline has no other area.
        float margin = 2f * 72f / dpi / scale;
        if (style is not null)
        {
            box = Inflate(box, margin);
        }

        if (placement.GetVisible(page.PageSize, content.CurrentTransform) is { } visible)
        {
            box = RectangleF.Intersect(box, visible) ?? default;
        }

        if (box.IsEmpty || !box.IsFinite)
        {
            return true;
        }

        box = Inflate(box, margin);
        Matrix3x2 toIsland = Matrix3x2.CreateTranslation(-box.X, -box.Y) * Matrix3x2.CreateScale(scale);
        var size = new SizeF(box.Width * scale, box.Height * scale);
        if (!size.IsFinite || !Matrix3x2.Invert(toIsland, out Matrix3x2 fromIsland))
        {
            return true;
        }

        var builder = new DisplayListBuilder(size);
        PaintId copy = new DisplayListBuilder.SubListImporter(builder, page).CopyPaint(paint);
        using (builder.Transform(toIsland))
        {
            if (opacity < 1f)
            {
                builder.PushLayer(new LayerParams(opacity));
            }

            if (style is null)
            {
                // An image paint is placed by the bounds of its shape, a pattern is not and can go beyond them.
                builder.FillPath(builder.AddPath(CreateRectangle(paint is ImagePaint ? cover : box)), copy);
            }
            else
            {
                builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), copy);
            }

            if (opacity < 1f)
            {
                builder.PopLayer();
            }
        }

        DisplayList island = builder.Build();
        if (island.CommandCount == 0)
        {
            return true;
        }

        var request = IslandRequest.ForCommandRange(island, 0, island.CommandCount, new RectangleF(0f, 0f, size.Width, size.Height), dpi, IslandBackground.Transparent);
        if (style is not null)
        {
            return islands.TryDrawRequest(content, request, fromIsland, resources, ct);
        }

        if (!content.TryPushClip(path, fillRule))
        {
            return false;
        }

        bool drawn = islands.TryDrawRequest(content, request, fromIsland, resources, ct);
        content.PopClip();
        return drawn;
    }

    /// <summary>Gets the bounds of what a fill or stroke paints.</summary>
    /// <param name="path">The path.</param>
    /// <param name="style">The stroke, or <see langword="null"/> for a fill.</param>
    public static RectangleF GetCover(Path path, StrokeStyle? style)
    {
        RectangleF bounds = path.Bounds;
        if (style is null)
        {
            return bounds;
        }

        float reach = style.Width * (style.Join == StrokeJoin.Miter ? Math.Max(style.MiterLimit, 1f) : 1f) / 2f;

        // The corners of square caps are further out than half the width.
        reach = Math.Max(reach, style.Width * 0.75f);
        return Inflate(bounds, reach);
    }

    private static RectangleF Inflate(RectangleF bounds, float margin)
    {
        return new RectangleF(bounds.X - margin, bounds.Y - margin, bounds.Width + (2f * margin), bounds.Height + (2f * margin));
    }

    private static Path CreateRectangle(RectangleF bounds)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(bounds.Left, bounds.Top))
            .LineTo(new Vector2(bounds.Right, bounds.Top))
            .LineTo(new Vector2(bounds.Right, bounds.Bottom))
            .LineTo(new Vector2(bounds.Left, bounds.Bottom))
            .Close()
            .ToPath();
    }
}
