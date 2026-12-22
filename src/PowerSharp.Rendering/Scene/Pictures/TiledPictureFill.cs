// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws a picture as tiles (FR-SCN-214, spec 24 section 6.9).</summary>
/// <remarks>
/// <para>
/// Measured in PowerPoint: a tile has the natural size of the whole picture times the scale, also when the picture is cropped: the crop is
/// stretched over it. A negative crop does not leave gaps; the tiles repeat at the size of the picture in the tile. The <c>dpi</c> of the fill is
/// ignored and the offsets are not scaled.
/// </para>
/// <para>
/// The first tile of an image paint is placed against the bounds of the area it fills, so an offset cannot be a part of the paint. The filled area is
/// therefore a rectangle that starts at the corner of a tile, clipped to the outline.
/// </para>
/// </remarks>
internal static class TiledPictureFill
{
    private const float PointsPerInch = 72;

    /// <summary>Draws the tiles inside of the outline of an area.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="image">The image, cropped to the part of the picture that is seen.</param>
    /// <param name="tile">The offsets, scales, flips and alignment.</param>
    /// <param name="crop">The declared source rectangle.</param>
    /// <param name="frame">The box that the tiles are aligned in.</param>
    /// <param name="area">What is filled.</param>
    internal static void Draw(DisplayListBuilder builder, ImageResource image, TileMode tile, RelativeRect crop, in PaintFrame frame, FillArea area)
    {
        var scale = new Vector2((float)Math.Abs(tile.ScaleX.ToFraction()), (float)Math.Abs(tile.ScaleY.ToFraction()));
        var part = new Vector2((float)PicturePlacement.GetWidth(crop), (float)PicturePlacement.GetHeight(crop));
        if (scale.X == 0 || scale.Y == 0 || !Matrix3x2.Invert(frame.Transform, out Matrix3x2 toFrame))
        {
            return;
        }

        Vector2 size = new Vector2(image.PixelSize.Width / image.DpiX, image.PixelSize.Height / image.DpiY) * PointsPerInch * scale;
        Vector2 cell = size * new Vector2(image.Crop.Width, image.Crop.Height) / part;
        Vector2 padding = size * new Vector2(image.Crop.X - (float)crop.Left.ToFraction(), image.Crop.Y - (float)crop.Top.ToFraction()) / part;
        int alignment = (int)tile.Alignment;
        var free = new Vector2(frame.Box.Width - size.X, frame.Box.Height - size.Y);
        Vector2 origin = new Vector2(frame.Box.X, frame.Box.Y)
            + (free * new Vector2((alignment % 3) / 2f, (alignment / 3) / 2f))
            + new Vector2(tile.OffsetX.ToPagePoints(), tile.OffsetY.ToPagePoints())
            + padding;

        RectangleF bounds = GetBounds(area.Outline.Bounds, toFrame);
        float left = GetTileStart(origin.X, cell.X, bounds.Left, tile.Flip is TileFlip.X or TileFlip.XY);
        float top = GetTileStart(origin.Y, cell.Y, bounds.Top, tile.Flip is TileFlip.Y or TileFlip.XY);
        PaintId paint = builder.AddPaint(new ImagePaint(builder.AddImage(image), Map(tile.Flip), ImageAlignment.TopLeft, scale.X / part.X, scale.Y / part.Y, Matrix3x2.Identity));
        const float Tolerance = 1e-3f;
        if (frame.Transform.IsIdentity && bounds.Left - left < Tolerance && bounds.Top - top < Tolerance)
        {
            builder.FillPath(builder.AddPath(area.Outline), paint, area.FillRule);
            return;
        }

        // The tiles are placed against the upright bounds of the rectangle, so its space must be the current one, not that of the paint.
        using BuilderScope clip = builder.Clip(builder.AddPath(area.Outline), area.FillRule);
        using BuilderScope transform = builder.Transform(frame.Transform);
        builder.FillPath(builder.AddPath(GetCover(left, top, bounds)), paint);
    }

    /// <summary>Gets where the last tile that starts at or before a position does. Mirrored tiles are counted in pairs, because the first one is not mirrored.</summary>
    private static float GetTileStart(float origin, float size, float position, bool isPaired)
    {
        double period = isPaired ? 2.0 * size : size;

        // A position at a seam belongs to the tile behind it, whatever the rounding.
        double index = Math.Floor(((position - origin) / period) + 1e-5);
        return (float)(origin + (index * period));
    }

    private static Path GetCover(float left, float top, RectangleF bounds)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(bounds.Right, top))
            .LineTo(new Vector2(bounds.Right, bounds.Bottom))
            .LineTo(new Vector2(left, bounds.Bottom))
            .Close()
            .ToPath();
    }

    private static RectangleF GetBounds(RectangleF box, Matrix3x2 matrix)
    {
        var center = Vector2.Transform(new Vector2(box.X + (box.Width / 2), box.Y + (box.Height / 2)), matrix);
        float x = ((Math.Abs(matrix.M11) * box.Width) + (Math.Abs(matrix.M21) * box.Height)) / 2;
        float y = ((Math.Abs(matrix.M12) * box.Width) + (Math.Abs(matrix.M22) * box.Height)) / 2;
        return RectangleF.FromEdges(center.X - x, center.Y - y, center.X + x, center.Y + y);
    }

    private static ImageTileMode Map(TileFlip flip)
    {
        return flip switch
        {
            TileFlip.X => ImageTileMode.FlipX,
            TileFlip.Y => ImageTileMode.FlipY,
            TileFlip.XY => ImageTileMode.FlipXY,
            _ => ImageTileMode.Tile,
        };
    }
}
