// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>A corner of a gradient: its place in device space and its color.</summary>
internal readonly record struct GradientVertex(Vector2 Position, Vector3 Color);

/// <summary>
/// Shades triangles by interpolating the colors of their corners (FR-IMG-404). The display list has no such paint, so the colors are computed
/// into an image, which is drawn inside the exact outline of the triangles.
/// </summary>
internal static class GouraudTriangles
{
    /// <summary>The size of the longer side of the image in pixels. The colors are linear, so more would add nothing visible.</summary>
    private const int ImageSide = 512;

    /// <summary>Draws the triangles whose corners <paramref name="indexes"/> names, three by three. The clip is set already.</summary>
    internal static void Draw(MetafileCanvas canvas, ReadOnlySpan<GradientVertex> vertices, ReadOnlySpan<int> indexes)
    {
        var outline = new PathBuilder();
        Vector2 min = new(float.PositiveInfinity);
        Vector2 max = new(float.NegativeInfinity);
        for (int i = 0; i < indexes.Length; i += 3)
        {
            Vector2 a = vertices[indexes[i]].Position;
            Vector2 b = vertices[indexes[i + 1]].Position;
            Vector2 c = vertices[indexes[i + 2]].Position;

            // One orientation for all, so that overlapping triangles do not cancel.
            if (Cross(b - a, c - a) < 0)
            {
                (b, c) = (c, b);
            }

            _ = outline.MoveTo(a).LineTo(b).LineTo(c).Close();
            min = Vector2.Min(min, Vector2.Min(a, Vector2.Min(b, c)));
            max = Vector2.Max(max, Vector2.Max(a, Vector2.Max(b, c)));
        }

        Vector2 size = max - min;
        float longest = Math.Max(size.X, size.Y);
        if (!(size.X > 0 && size.Y > 0) || !float.IsFinite(longest))
        {
            return;
        }

        int width = Math.Max(1, (int)MathF.Ceiling(ImageSide * size.X / longest));
        int height = Math.Max(1, (int)MathF.Ceiling(ImageSide * size.Y / longest));
        if (!canvas.Session.ChargePixels((long)width * height))
        {
            return;
        }

        using var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        var toPixels = new Vector2(width / size.X, height / size.Y);
        for (int i = 0; i < indexes.Length; i += 3)
        {
            if (!Shade(canvas.Session, image, Move(vertices[indexes[i]]), Move(vertices[indexes[i + 1]]), Move(vertices[indexes[i + 2]])))
            {
                return;
            }
        }

        if (canvas.Images.Add(image) is not { } resource)
        {
            return;
        }

        using (canvas.Builder.Clip(canvas.Builder.AddPath(outline.ToPath())))
        {
            var place = new Matrix3x2(size.X, 0, 0, size.Y, min.X, min.Y);
            canvas.DrawImage(resource, new RectangleF(0, 0, 1, 1), place, ImageInterpolation.Bilinear);
        }

        GradientVertex Move(GradientVertex vertex)
        {
            return vertex with { Position = (vertex.Position - min) * toPixels };
        }
    }

    // Writes the pixels of a triangle and of a margin of one pixel around it, which the outline cuts off; a pixel inside another triangle is
    // written again when that one is shaded, and a margin never replaces a pixel that has a color.
    private static bool Shade(MetafileSession session, RasterImage image, GradientVertex a, GradientVertex b, GradientVertex c)
    {
        float area = Cross(b.Position - a.Position, c.Position - a.Position);
        if (area == 0 || !float.IsFinite(area))
        {
            return true;
        }

        const float Margin = 1.5f;
        Vector2 min = Vector2.Min(a.Position, Vector2.Min(b.Position, c.Position)) - new Vector2(Margin);
        Vector2 max = Vector2.Max(a.Position, Vector2.Max(b.Position, c.Position)) + new Vector2(Margin);
        int left = Math.Clamp((int)MathF.Floor(min.X), 0, image.Width);
        int top = Math.Clamp((int)MathF.Floor(min.Y), 0, image.Height);
        int right = Math.Clamp((int)MathF.Ceiling(max.X), 0, image.Width);
        int bottom = Math.Clamp((int)MathF.Ceiling(max.Y), 0, image.Height);
        if (!session.ChargePixels((long)(right - left) * (bottom - top)))
        {
            return false;
        }

        // A barycentric weight falls by the length of the opposite side over the area per pixel.
        float slackA = -Margin * (c.Position - b.Position).Length() / MathF.Abs(area);
        float slackB = -Margin * (a.Position - c.Position).Length() / MathF.Abs(area);
        float slackC = -Margin * (b.Position - a.Position).Length() / MathF.Abs(area);
        for (int y = top; y < bottom; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = left; x < right; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float wa = Cross(c.Position - b.Position, p - b.Position) / area;
                float wb = Cross(a.Position - c.Position, p - c.Position) / area;
                float wc = 1f - wa - wb;
                bool inside = wa >= 0 && wb >= 0 && wc >= 0;
                Span<byte> pixel = row.Slice(x * 4, 4);
                if (!inside && (wa < slackA || wb < slackB || wc < slackC || pixel[3] != 0))
                {
                    continue;
                }

                Vector3 color = Vector3.Clamp((a.Color * wa) + (b.Color * wb) + (c.Color * wc), Vector3.Zero, Vector3.One) * 255f;
                pixel[0] = (byte)(color.X + 0.5f);
                pixel[1] = (byte)(color.Y + 0.5f);
                pixel[2] = (byte)(color.Z + 0.5f);
                pixel[3] = 255;
            }
        }

        return true;
    }

    private static float Cross(Vector2 a, Vector2 b)
    {
        return (a.X * b.Y) - (a.Y * b.X);
    }
}
