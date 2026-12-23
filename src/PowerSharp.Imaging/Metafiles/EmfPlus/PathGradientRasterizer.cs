// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Metafiles.EmfPlus;

/// <summary>
/// Shades a path gradient with several surround colors (FR-IMG-454, spec 14 section 6.8.2): the boundary and the center make a fan of triangles,
/// the colors of the boundary are interpolated along each side and mixed with the center color by the barycentric weight of the center. Focus
/// scales have no effect with several surround colors: GDI+ ignores them (measured). The
/// display list has no such paint, so the colors are computed into an image.
/// </summary>
internal static class PathGradientRasterizer
{
    private const int ImageSide = 512;
    private const int CurveSteps = 16;
    private const int MaxCorners = 4096;

    /// <summary>Fills a path of the device space. The result is false when the gradient cannot be computed.</summary>
    /// <param name="canvas">The canvas, whose clip is set.</param>
    /// <param name="path">The path to fill, in device space.</param>
    /// <param name="rule">Its fill rule.</param>
    /// <param name="brush">The brush.</param>
    /// <param name="toDevice">The matrix from the space of the boundary to device pixels.</param>
    internal static bool Fill(MetafileCanvas canvas, Path path, FillRule rule, EmfPlusBrush brush, in Matrix3x2 toDevice)
    {
        Path boundary = brush.Boundary!;
        RectangleF bounds = boundary.Bounds;
        if (canvas.Session.Blobs is null || !(bounds.Width > 0 && bounds.Height > 0) || !float.IsFinite(bounds.Width + bounds.Height))
        {
            return false;
        }

        List<(Vector2 At, Vector4 Color)>? corners = Corners(boundary, brush.SurroundColors);
        if (corners is null || corners.Count < 2)
        {
            return false;
        }

        float x = new Vector2(toDevice.M11, toDevice.M12).Length() * bounds.Width;
        float y = new Vector2(toDevice.M21, toDevice.M22).Length() * bounds.Height;
        float longest = Math.Max(x, y);
        if (!(longest > 0) || !float.IsFinite(longest))
        {
            return false;
        }

        float scale = Math.Min(1f, ImageSide / longest);
        int width = Math.Clamp((int)MathF.Ceiling(x * scale), 1, ImageSide);
        int height = Math.Clamp((int)MathF.Ceiling(y * scale), 1, ImageSide);
        if (!canvas.Session.ChargePixels((long)width * height))
        {
            return false;
        }

        var origin = new Vector2(bounds.X, bounds.Y);
        var toPixels = new Vector2(width / bounds.Width, height / bounds.Height);
        Vector2 center = (brush.Center - origin) * toPixels;
        Vector4 centerColor = ToVector(brush.Color);
        using var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        var apex = new Corner(center, default, 0f, 1f);
        for (int i = 0; i < corners.Count; i++)
        {
            (Vector2 At, Vector4 Color) a = corners[i];
            (Vector2 At, Vector4 Color) b = corners[(i + 1) % corners.Count];
            var outerA = new Corner((a.At - origin) * toPixels, a.Color, 1f, 0f);
            var outerB = new Corner((b.At - origin) * toPixels, b.Color, 1f, 0f);
            bool ok = Shade(canvas.Session, image, brush, centerColor, outerA, outerB, apex);
            if (!ok)
            {
                return true;
            }
        }

        if (canvas.Images.Add(image) is not { } resource)
        {
            return false;
        }

        DisplayListBuilder builder = canvas.Builder;
        int depth = builder.ScopeDepth;
        builder.PushClip(builder.AddPath(PathTransform.Transform(boundary, toDevice)), FillRule.NonZero);
        builder.PushClip(builder.AddPath(path), rule);
        var place = new Matrix3x2(bounds.Width, 0, 0, bounds.Height, bounds.X, bounds.Y);
        canvas.DrawImage(resource, new RectangleF(0, 0, 1, 1), place * toDevice, ImageInterpolation.Bilinear);
        builder.CloseScopesTo(depth);
        return true;
    }

    // The points of the boundary with their colors; a color belongs to a point of the path, the last one repeats, and curves are cut into lines.
    private static List<(Vector2 At, Vector4 Color)>? Corners(Path boundary, uint[] colors)
    {
        var corners = new List<(Vector2, Vector4)>();
        ReadOnlySpan<PathVerb> verbs = boundary.Verbs;
        ReadOnlySpan<Vector2> points = boundary.Points;
        int next = 0;
        int anchor = 0;
        Vector2 current = default;
        foreach (PathVerb verb in verbs)
        {
            if (corners.Count > MaxCorners)
            {
                return null;
            }

            switch (verb)
            {
                case PathVerb.MoveTo or PathVerb.LineTo:
                    current = points[next++];
                    Add(current, Color(anchor++));
                    break;
                case PathVerb.CubicTo:
                    Vector2 c1 = points[next];
                    Vector2 c2 = points[next + 1];
                    Vector2 end = points[next + 2];
                    next += 3;
                    Vector4 from = Color(anchor - 1);
                    Vector4 to = Color(anchor + 2);
                    anchor += 3;
                    for (int i = 1; i <= CurveSteps; i++)
                    {
                        float t = i / (float)CurveSteps;
                        float u = 1f - t;
                        Add((current * (u * u * u)) + (c1 * (3f * u * u * t)) + (c2 * (3f * u * t * t)) + (end * (t * t * t)), Vector4.Lerp(from, to, t));
                    }

                    current = end;
                    break;
                case PathVerb.Close:
                    break;
                default:
                    return null;
            }
        }

        return corners;

        Vector4 Color(int index)
        {
            return ToVector(colors[Math.Clamp(index, 0, colors.Length - 1)]);
        }

        void Add(Vector2 at, Vector4 color)
        {
            corners.Add((at, color));
        }
    }

    private static Vector4 ToVector(uint argb)
    {
        return new Vector4((argb >> 16) & 0xFF, (argb >> 8) & 0xFF, argb & 0xFF, argb >> 24);
    }

    // The share of the center color at a weight of the center: the weight itself, or what the blend factors give. With several surround colors
    // GDI+ takes the factor at the distance from the center as the share of the surround colors (measured); with one color it does not.
    private static float Blend(EmfPlusBrush brush, float weight)
    {
        float[] positions = brush.Positions;
        float[] factors = brush.Factors;
        if (positions.Length == 0 || factors.Length != positions.Length)
        {
            return weight;
        }

        for (int i = 1; i < positions.Length; i++)
        {
            if (weight <= positions[i])
            {
                float span = positions[i] - positions[i - 1];
                float part = span > 0 ? Math.Clamp((weight - positions[i - 1]) / span, 0f, 1f) : 1f;
                return Math.Clamp(factors[i - 1] + ((factors[i] - factors[i - 1]) * part), 0f, 1f);
            }
        }

        return Math.Clamp(factors[^1], 0f, 1f);
    }

    // Writes the pixels of a triangle and of a margin around it, which the outline cuts off; a margin never replaces a pixel that has a color.
    private static bool Shade(MetafileSession session, RasterImage image, EmfPlusBrush brush, Vector4 center, in Corner a, in Corner b, in Corner c)
    {
        float area = Cross(b.At - a.At, c.At - a.At);
        if (!(MathF.Abs(area) > 1e-6f) || !float.IsFinite(area))
        {
            return true;
        }

        const float Margin = 1.5f;
        Vector2 min = Vector2.Min(a.At, Vector2.Min(b.At, c.At)) - new Vector2(Margin);
        Vector2 max = Vector2.Max(a.At, Vector2.Max(b.At, c.At)) + new Vector2(Margin);
        int left = (int)Math.Clamp(MathF.Floor(min.X), 0f, image.Width);
        int top = (int)Math.Clamp(MathF.Floor(min.Y), 0f, image.Height);
        int right = (int)Math.Clamp(MathF.Ceiling(max.X), 0f, image.Width);
        int bottom = (int)Math.Clamp(MathF.Ceiling(max.Y), 0f, image.Height);
        if (!session.ChargePixels((long)(right - left) * (bottom - top)))
        {
            return false;
        }

        float slackA = -Margin * (c.At - b.At).Length() / MathF.Abs(area);
        float slackB = -Margin * (a.At - c.At).Length() / MathF.Abs(area);
        float slackC = -Margin * (b.At - a.At).Length() / MathF.Abs(area);
        for (int y = top; y < bottom; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = left; x < right; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float wa = Cross(c.At - b.At, p - b.At) / area;
                float wb = Cross(a.At - c.At, p - c.At) / area;
                float wc = 1f - wa - wb;
                bool inside = wa >= 0 && wb >= 0 && wc >= 0;
                Span<byte> pixel = row.Slice(x * 4, 4);
                if (!inside && (wa < slackA || wb < slackB || wc < slackC || pixel[3] != 0))
                {
                    continue;
                }

                float sa = Math.Max(wa, 0f) * a.Share;
                float sb = Math.Max(wb, 0f) * b.Share;
                float sc = Math.Max(wc, 0f) * c.Share;
                float share = sa + sb + sc;
                Vector4 surround = share > 0 ? ((a.Color * sa) + (b.Color * sb) + (c.Color * sc)) / share : center;
                float weight = Math.Clamp((wa * a.Weight) + (wb * b.Weight) + (wc * c.Weight), 0f, 1f);
                Vector4 color = Vector4.Lerp(surround, center, 1f - Blend(brush, 1f - weight)) + new Vector4(0.5f);
                pixel[0] = (byte)color.X;
                pixel[1] = (byte)color.Y;
                pixel[2] = (byte)color.Z;
                pixel[3] = (byte)color.W;
            }
        }

        return true;
    }

    private static float Cross(Vector2 a, Vector2 b)
    {
        return (a.X * b.Y) - (a.Y * b.X);
    }

    // A corner of a triangle: its pixel, its surround color and how much that color counts, and the weight of the center there.
    private readonly record struct Corner(Vector2 At, Vector4 Color, float Share, float Weight);
}
