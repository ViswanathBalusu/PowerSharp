// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Codecs.Pict;

/// <summary>What is done with a shape, in the order of the opcodes.</summary>
internal enum PictVerb
{
    Frame,
    Paint,
    Erase,
    Invert,
    Fill,
}

/// <summary>
/// Draws the shapes and images of a picture with patterns and transfer modes. The pen hangs to the right of and below its position, so lines and
/// frames are filled areas and no strokes.
/// </summary>
internal sealed class PictPainter
{
    internal const int CopyPattern = 8;
    internal const int TransparentMode = 36;

    private const int DitherFlag = 64;
    private const uint White = 0xFFFFFF;

    private readonly MetafileCanvas _canvas;
    private ClipRegion _clip = ClipRegion.Unbounded;
    private ClipRegion _deviceClip = ClipRegion.Unbounded;
    private Vector2 _shift;

    internal PictPainter(MetafileCanvas canvas)
    {
        _canvas = canvas;
    }

    internal MetafileCanvas Canvas => _canvas;

    internal uint Foreground { get; set; }

    internal uint Background { get; set; } = White;

    internal PictPattern PenPattern { get; set; } = PictPattern.Black;

    internal PictPattern FillPattern { get; set; } = PictPattern.Black;

    internal PictPattern BackPattern { get; set; } = PictPattern.White;

    internal int PenMode { get; set; } = CopyPattern;

    /// <summary>Gets or sets the size of the pen; nothing is drawn with one that has no width or no height.</summary>
    internal Vector2 Pen { get; set; } = Vector2.One;

    internal ClipRegion Clip
    {
        set
        {
            _clip = value;
            _deviceClip = value.Offset(_shift);
        }
    }

    private bool HasPen => Pen.X > 0 && Pen.Y > 0;

    /// <summary>Moves the origin of the coordinates that follow. The clip is given in these coordinates too.</summary>
    internal void MoveOrigin(Vector2 distance)
    {
        _shift -= distance;
        _deviceClip = _clip.Offset(_shift);
    }

    internal void Rectangle(PictVerb verb, GdiBox box)
    {
        if (IsEmpty(box))
        {
            return;
        }

        Shape(verb, GdiArcs.Rectangle(box), Inside(box) is { } inside ? GdiArcs.Rectangle(inside) : null);
    }

    internal void RoundRectangle(PictVerb verb, GdiBox box, Vector2 corner)
    {
        if (IsEmpty(box))
        {
            return;
        }

        var inner = Vector2.Max(corner - (2 * Pen), Vector2.Zero);
        Shape(verb, GdiArcs.RoundRectangle(box, corner), Inside(box) is { } inside ? GdiArcs.RoundRectangle(inside, inner) : null);
    }

    internal void Oval(PictVerb verb, GdiBox box)
    {
        if (IsEmpty(box))
        {
            return;
        }

        Shape(verb, GdiArcs.Ellipse(box), Inside(box) is { } inside ? GdiArcs.Ellipse(inside) : null);
    }

    /// <summary>
    /// Draws a wedge, or the part of a frame in it. Angles are degrees from the top, clockwise, in a circle that is then stretched to the
    /// rectangle: 45 is the corner of any rectangle.
    /// </summary>
    internal void Arc(PictVerb verb, GdiBox box, int start, int sweep)
    {
        if (IsEmpty(box) || sweep == 0)
        {
            return;
        }

        if (Math.Abs(sweep) >= 360)
        {
            Oval(verb, box);
            return;
        }

        const float Degree = MathF.PI / 180f;
        float from = ((start % 360) - 90) * Degree;
        float turn = sweep * Degree;
        Vector2 radii = new Vector2(box.Width, box.Height) / 2f;
        PathBuilder path = new();
        if (verb == PictVerb.Frame && Inside(box) is { } inside)
        {
            Vector2 inner = new Vector2(inside.Width, inside.Height) / 2f;
            _ = path.MoveTo(GdiArcs.PointAt(box.Center, radii, from)).ArcTo(box.Center, radii, 0f, from, turn)
                .LineTo(GdiArcs.PointAt(box.Center, inner, from + turn)).ArcTo(box.Center, inner, 0f, from + turn, -turn).Close();
        }
        else
        {
            _ = path.MoveTo(box.Center).LineTo(GdiArcs.PointAt(box.Center, radii, from)).ArcTo(box.Center, radii, 0f, from, turn).Close();
        }

        Fill(verb, path.ToPath(), FillRule.NonZero);
    }

    internal void Polygon(PictVerb verb, Vector2[] points)
    {
        if (points.Length < 2)
        {
            return;
        }

        var path = new PathBuilder();
        if (verb == PictVerb.Frame)
        {
            for (int i = 1; i < points.Length; i++)
            {
                AddLine(path, points[i - 1], points[i]);
            }

            Fill(verb, path.ToPath(), FillRule.NonZero);
            return;
        }

        _ = path.MoveTo(points[0]);
        foreach (Vector2 point in points.AsSpan(1))
        {
            _ = path.LineTo(point);
        }

        Fill(verb, path.Close().ToPath(), FillRule.EvenOdd);
    }

    internal void Region(PictVerb verb, ClipRegion region)
    {
        ClipRegion? drawn = region;
        if (verb == PictVerb.Frame)
        {
            // What the pen covers when it moves along the inside: the region without the part that stays in it when it moves by the pen.
            ClipRegion? inside = region;
            for (int i = 0; i < 9 && inside is not null; i++)
            {
                inside = ClipRegion.Combine(inside, region.Offset(Pen * new Vector2((i % 3) - 1, (i / 3) - 1)), RegionOperation.And);
            }

            drawn = inside is null ? null : ClipRegion.Combine(region, inside, RegionOperation.Exclude);
        }

        if (drawn?.TryGetPath(out FillRule rule) is not { } path)
        {
            _canvas.Session.Approximated("frame of a region with many parts");
            return;
        }

        Fill(verb, path, rule);
    }

    internal void Line(Vector2 from, Vector2 to)
    {
        var path = new PathBuilder();
        AddLine(path, from, to);
        Fill(PictVerb.Frame, path.ToPath(), FillRule.NonZero);
    }

    /// <summary>Draws a part of an image.</summary>
    /// <param name="image">The image.</param>
    /// <param name="source">The part, normalized.</param>
    /// <param name="place">The matrix from the unit square, which the part fills, to the coordinates of the picture.</param>
    /// <param name="mask">The region in which the image is drawn, or <see langword="null"/>.</param>
    /// <param name="isInverting">Whether white pixels invert what is below them.</param>
    internal void Image(MetafileImage image, RectangleF source, in Matrix3x2 place, ClipRegion? mask, bool isInverting)
    {
        ClipRegion clip = _deviceClip;
        if (mask is not null)
        {
            if (ClipRegion.Combine(clip, mask.Offset(_shift), RegionOperation.And) is { } both)
            {
                clip = both;
            }
            else
            {
                _canvas.Session.Approximated("clip with many parts");
            }
        }

        Matrix3x2 matrix = place;
        Draw(clip, isInverting, () => _canvas.DrawImage(image, source, matrix, ImageInterpolation.Bilinear));
    }

    /// <summary>Runs commands inside the clip, in the coordinates of the picture.</summary>
    internal void Draw(bool isInverting, Action commands)
    {
        Draw(_deviceClip, isInverting, commands);
    }

    private static bool IsEmpty(GdiBox box)
    {
        return !(box.Width > 0 && box.Height > 0);
    }

    // The corners of the pen at both ends, clockwise, so that the lines of a polygon add up.
    private void AddLine(PathBuilder path, Vector2 from, Vector2 to)
    {
        if (from.X > to.X || (from.X == to.X && from.Y > to.Y))
        {
            (from, to) = (to, from);
        }

        var right = new Vector2(Pen.X, 0);
        var down = new Vector2(0, Pen.Y);
        _ = path.MoveTo(from);
        _ = from.Y <= to.Y
            ? path.LineTo(from + right).LineTo(to + right).LineTo(to + Pen).LineTo(to + down).LineTo(from + down)
            : path.LineTo(to).LineTo(to + right).LineTo(to + Pen).LineTo(from + Pen).LineTo(from + down);
        _ = path.Close();
    }

    // The part of a rectangle that a frame leaves free, or null when the pen covers all of it.
    private GdiBox? Inside(GdiBox box)
    {
        var inside = new GdiBox(box.Left + Pen.X, box.Top + Pen.Y, box.Right - Pen.X, box.Bottom - Pen.Y);
        return IsEmpty(inside) ? null : inside;
    }

    private void Shape(PictVerb verb, Path outline, Path? inside)
    {
        if (verb == PictVerb.Frame && inside is not null)
        {
            var ring = new PathBuilder();
            PathBracket.Append(ring, outline);
            PathBracket.Append(ring, inside);
            outline = ring.ToPath();
        }

        Fill(verb, outline, FillRule.EvenOdd);
    }

    private void Fill(PictVerb verb, Path path, FillRule rule)
    {
        switch (verb)
        {
            case PictVerb.Invert:
                Draw(true, () => _canvas.Fill(path, rule, MetafileCanvas.Solid(White)));
                break;
            case PictVerb.Erase:
                Fill(path, rule, BackPattern, CopyPattern);
                break;
            case PictVerb.Fill:
                Fill(path, rule, FillPattern, CopyPattern);
                break;
            case PictVerb.Frame when !HasPen:
                break;
            default:
                Fill(path, rule, PenPattern, PenMode);
                break;
        }
    }

    private void Fill(Path path, FillRule rule, PictPattern pattern, int mode)
    {
        mode &= ~DitherFlag;
        if (mode >= 16 && mode != TransparentMode)
        {
            _canvas.Session.Approximated("transfer mode");
        }

        // Copy, or, exclusive or, and clear, each also with the inverted pattern.
        int operation = mode < 16 ? mode & 3 : mode == TransparentMode ? 1 : 0;
        ulong mask = mode < 16 && (mode & 4) != 0 ? ~pattern.Mask : pattern.Mask;
        Paint? paint;
        if (operation == 0 && pattern.Tile is { } tile)
        {
            paint = PatternPaint.FromImage(tile.Id, new RectangleF(0, 0, tile.Width, tile.Height), Matrix3x2.Identity);
        }
        else if (operation == 0 && pattern.Color is { } color)
        {
            paint = MetafileCanvas.Solid(color);
        }
        else
        {
            uint set = operation switch { 2 => White, 3 => Background, _ => Foreground };
            paint = mask switch
            {
                ulong.MaxValue => MetafileCanvas.Solid(set),
                0 when operation == 0 => MetafileCanvas.Solid(Background),
                0 => null,
                _ => HatchTiles.CreatePaint(_canvas, mask, MetafileCanvas.ToColor(set), operation == 0 ? MetafileCanvas.ToColor(Background) : (ColorF?)null, Vector2.Zero),
            };
        }

        if (paint is not null)
        {
            Draw(operation == 2, () => _canvas.Fill(path, rule, paint));
        }
    }

    private void Draw(ClipRegion clip, bool isInverting, Action commands)
    {
        if (clip.IsEmpty)
        {
            return;
        }

        _canvas.SetClip(clip);
        DisplayListBuilder builder = _canvas.Builder;
        int depth = builder.ScopeDepth;
        if (isInverting)
        {
            _canvas.BeginBlend(BlendMode.Difference);
        }

        if (_shift != Vector2.Zero)
        {
            builder.PushTransform(Matrix3x2.CreateTranslation(_shift));
        }

        commands();
        builder.CloseScopesTo(depth);
    }
}
