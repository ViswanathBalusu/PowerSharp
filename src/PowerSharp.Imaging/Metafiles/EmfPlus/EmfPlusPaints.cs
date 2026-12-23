// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles.EmfPlus;

/// <summary>Turns EMF+ brushes into paints in device space (FR-IMG-454, spec 14 section 6.8.2).</summary>
internal sealed class EmfPlusPaints
{
    private const uint Clamp = 4;

    private readonly MetafileCanvas _canvas;
    private readonly Dictionary<EmfPlusImage, MetafileImage?> _images = new(ReferenceEqualityComparer.Instance);

    internal EmfPlusPaints(MetafileCanvas canvas)
    {
        _canvas = canvas;
    }

    internal static ColorF ToColor(uint argb)
    {
        return new ColorF(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, (argb >> 24) / 255f);
    }

    /// <summary>Gets the resource of a bitmap, which is decoded once.</summary>
    internal MetafileImage? GetImage(EmfPlusImage image)
    {
        if (!_images.TryGetValue(image, out MetafileImage? known))
        {
            using RasterImage? decoded = EmfPlusBitmaps.Decode(_canvas.Images, _canvas.Session, image);
            known = decoded is null ? null : _canvas.Images.Add(decoded);
            _images[image] = known;
        }

        return known;
    }

    /// <summary>Fills a path of the device space. Brushes that end somewhere only paint up to there.</summary>
    internal void Fill(Path path, FillRule rule, EmfPlusBrush brush, in Matrix3x2 toDevice, Vector2 origin)
    {
        DisplayListBuilder builder = _canvas.Builder;
        Matrix3x2 transform = brush.Transform * toDevice;
        if (brush is { Kind: EmfPlusBrushKind.PathGradient, HasSeveralSurroundColors: true, Colors.Length: 0 }
            && MappingTransform.IsFinite(transform) && PathGradientRasterizer.Fill(_canvas, path, rule, brush, transform))
        {
            return;
        }

        if (brush is { Kind: EmfPlusBrushKind.PathGradient, Boundary: { } boundary })
        {
            using BuilderScope scope = builder.Clip(builder.AddPath(PathTransform.Transform(boundary, transform)));
            _canvas.Fill(path, rule, CreatePaint(brush, toDevice, origin)!);
        }
        else if (brush is { Kind: EmfPlusBrushKind.Texture, Wrap: Clamp, Image: { IsMetafile: false } texture })
        {
            if (GetImage(texture) is { } image && !path.IsEmpty)
            {
                using BuilderScope scope = builder.Clip(builder.AddPath(path), rule);
                _canvas.DrawImage(image, new RectangleF(0, 0, 1, 1), Matrix3x2.CreateScale(image.Width, image.Height) * transform, ImageInterpolation.Bilinear);
            }
        }
        else if (brush is { Kind: EmfPlusBrushKind.Texture, Image: { IsMetafile: false } tile } && FillTiles(path, rule, brush.Wrap, tile, transform))
        {
            // The tiles have been drawn.
        }
        else if (CreatePaint(brush, toDevice, origin) is { } paint)
        {
            _canvas.Fill(path, rule, paint);
        }
    }

    /// <summary>Creates the paint of a brush, or returns <see langword="null"/> when it cannot be shown; that is then reported.</summary>
    /// <param name="brush">The brush.</param>
    /// <param name="toDevice">The matrix from world units to device pixels.</param>
    /// <param name="origin">The rendering origin, where the tiles of hatches start.</param>
    internal Paint? CreatePaint(EmfPlusBrush brush, in Matrix3x2 toDevice, Vector2 origin)
    {
        Matrix3x2 transform = brush.Transform * toDevice;
        if (!MappingTransform.IsFinite(transform))
        {
            return null;
        }

        switch (brush.Kind)
        {
            case EmfPlusBrushKind.Solid:
                return new SolidPaint(ToColor(brush.Color));
            case EmfPlusBrushKind.Hatch:
                return HatchTiles.EmfPlus(brush.Hatch) is { } mask
                    ? HatchTiles.CreatePaint(_canvas, mask, ToColor(brush.Color), ToColor(brush.Second), origin)
                    : new SolidPaint(ToColor(brush.Color));
            case EmfPlusBrushKind.Texture:
                return CreateTexture(brush, transform);
            case EmfPlusBrushKind.PathGradient:
                return CreatePathGradient(brush, transform);
            default:
                RectangleF r = brush.Rectangle;

                // The colors change along the upper edge of the rectangle; brushes at an angle have a transform.
                PointF end = brush.IsVertical ? new PointF(r.X, r.Y + r.Height) : new PointF(r.X + r.Width, r.Y);
                ExtendMode extend = brush.Wrap switch
                {
                    Clamp => ExtendMode.Pad,
                    3 => ExtendMode.Reflect,
                    1 when !brush.IsVertical => ExtendMode.Reflect,
                    2 when brush.IsVertical => ExtendMode.Reflect,
                    _ => ExtendMode.Repeat,
                };
                return new LinearGradientPaint(new PointF(r.X, r.Y), end, CreateStops(brush, false), extend, Space(brush), transform: transform);
        }
    }

    private static GradientSpace Space(EmfPlusBrush brush)
    {
        return brush.IsGammaCorrected ? GradientSpace.LinearSrgb : GradientSpace.Srgb;
    }

    // The positions of a path gradient start at the boundary, where the color of the paint is that of offset 1.
    private static GradientStops CreateStops(EmfPlusBrush brush, bool fromBoundary)
    {
        ColorF start = ToColor(fromBoundary ? brush.Second : brush.Color);
        ColorF end = ToColor(fromBoundary ? brush.Color : brush.Second);
        var stops = new List<GradientStop>();
        float last = 0f;
        for (int i = 0; i < brush.Positions.Length; i++)
        {
            // Positions that go back stay where the one before was.
            last = Math.Clamp(brush.Positions[i], last, 1f);
            ColorF color = brush.Colors.Length > 0 ? ToColor(brush.Colors[i]) : Mix(start, end, Math.Clamp(brush.Factors[i], 0f, 1f));
            stops.Add(new GradientStop(last, color));
        }

        if (stops.Count == 0)
        {
            stops.Add(new GradientStop(0f, start));
            stops.Add(new GradientStop(1f, end));
        }

        if (fromBoundary)
        {
            stops.Reverse();
            for (int i = 0; i < stops.Count; i++)
            {
                stops[i] = new GradientStop(1f - stops[i].Offset, stops[i].Color);
            }
        }

        return GradientStops.Create(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(stops));
    }

    private static ColorF Mix(ColorF a, ColorF b, float t)
    {
        return new ColorF(a.R + ((b.R - a.R) * t), a.G + ((b.G - a.G) * t), a.B + ((b.B - a.B) * t), a.A + ((b.A - a.A) * t));
    }

    private Paint CreatePathGradient(EmfPlusBrush brush, in Matrix3x2 transform)
    {
        if (brush.HasSeveralSurroundColors && brush.Colors.Length == 0)
        {
            _canvas.Session.Approximated("path gradient with several surround colors");
        }

        // The focus is the bounding box of the boundary, shrunk towards the center point.
        RectangleF bounds = brush.Boundary!.Bounds;
        float x = Math.Clamp(brush.Focus.X, 0f, 1f);
        float y = Math.Clamp(brush.Focus.Y, 0f, 1f);
        var focus = new RectangleF(
            brush.Center.X + ((bounds.X - brush.Center.X) * x), brush.Center.Y + ((bounds.Y - brush.Center.Y) * y), bounds.Width * x, bounds.Height * y);

        // In a rectangle the colors run straight from the focus to each side, however close the focus is to a side.
        if (ClipRegion.TryGetRectangle(brush.Boundary, out RectangleF rectangle))
        {
            return new RectGradientPaint(focus, rectangle, CreateStops(brush, true), Space(brush), transform: transform);
        }

        return new ShapeGradientPaint(_canvas.Builder.AddPath(brush.Boundary), focus, CreateStops(brush, true), Space(brush), transform: transform);
    }

    // A pattern paint rounds its tiles to whole pixels of the picture, but GDI+ repeats a texture at exactly the size that its matrix gives. An image paint does so too. Its first tile is at the
    // corner of what it fills, so that it fills a rectangle that starts with a whole tile, within the path. The tiles of a turned texture are exact in both.
    private bool FillTiles(Path path, FillRule rule, uint wrap, EmfPlusImage texture, in Matrix3x2 transform)
    {
        const float Largest = 1 << 20;
        const float Turned = 1e-6f;
        RectangleF bounds = path.Bounds;
        if (path.IsEmpty
            || !MappingTransform.IsFinite(transform)
            || !Matrix3x2.Invert(transform, out Matrix3x2 inverse)
            || !MappingTransform.IsFinite(inverse)
            || MathF.Abs(transform.M12) > Turned * MathF.Abs(transform.M11)
            || MathF.Abs(transform.M21) > Turned * MathF.Abs(transform.M22)
            || MathF.Max(MathF.Max(MathF.Abs(bounds.X), MathF.Abs(bounds.Y)), MathF.Max(MathF.Abs(bounds.Right), MathF.Abs(bounds.Bottom))) > Largest
            || GetImage(texture) is not { } image)
        {
            return false;
        }

        // The natural size of an image without a resolution is that at 96 pixels per inch, in points.
        const float Scale = 96f / 72f;
        bool flipX = wrap is 1 or 3;
        bool flipY = wrap is 2 or 3;
        ImageTileMode mode = flipX ? flipY ? ImageTileMode.FlipXY : ImageTileMode.FlipX : flipY ? ImageTileMode.FlipY : ImageTileMode.Tile;
        var first = Vector2.Transform(new Vector2(bounds.X, bounds.Y), inverse);
        var last = Vector2.Transform(new Vector2(bounds.Right, bounds.Bottom), inverse);
        float left = StartOfTile(MathF.Min(first.X, last.X), flipX ? 2 * image.Width : image.Width);
        float top = StartOfTile(MathF.Min(first.Y, last.Y), flipY ? 2 * image.Height : image.Height);
        float right = MathF.Max(first.X, last.X);
        float bottom = MathF.Max(first.Y, last.Y);
        var area = new PathBuilder().MoveTo(new Vector2(left, top)).LineTo(new Vector2(right, top)).LineTo(new Vector2(right, bottom)).LineTo(new Vector2(left, bottom)).Close().ToPath();
        using BuilderScope scope = _canvas.Builder.Clip(_canvas.Builder.AddPath(path), rule);
        _canvas.Fill(PathTransform.Transform(area, transform), FillRule.NonZero, new ImagePaint(image.Id, mode, ImageAlignment.TopLeft, Scale, Scale, transform));
        return true;
    }

    private static float StartOfTile(float position, int size)
    {
        return MathF.Floor(position / size) * size;
    }

    private PatternPaint? CreateTexture(EmfPlusBrush brush, in Matrix3x2 transform)
    {
        if (brush.Image is not { } source || source.IsMetafile)
        {
            _canvas.Session.Approximated("texture brush of a metafile");
            return null;
        }

        if (GetImage(source) is not { } image)
        {
            return null;
        }

        int width = image.Width;
        int height = image.Height;
        bool flipX = brush.Wrap is 1 or 3;
        bool flipY = brush.Wrap is 2 or 3;
        if (!flipX && !flipY)
        {
            return PatternPaint.FromImage(image.Id, new RectangleF(0, 0, width, height), transform);
        }

        // One tile holds the image and its mirror images.
        DisplayListBuilder tile = _canvas.Builder.BeginSubList();
        var whole = new RectangleF(0, 0, 1, 1);
        for (int i = 0; i < 4; i++)
        {
            bool right = (i & 1) != 0;
            bool lower = (i & 2) != 0;
            if ((!right || flipX) && (!lower || flipY))
            {
                var place = new Matrix3x2(right ? -width : width, 0, 0, lower ? -height : height, right ? 2 * width : 0, lower ? 2 * height : 0);
                tile.DrawImage(image.Id, place, whole);
            }
        }

        return PatternPaint.FromSubList(tile.EndSubList(), new RectangleF(0, 0, flipX ? 2 * width : width, flipY ? 2 * height : height), transform);
    }
}
