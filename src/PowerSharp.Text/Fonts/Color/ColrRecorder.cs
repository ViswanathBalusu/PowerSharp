// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts.Variations;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>
/// Turns the paints of a color glyph into drawing commands (FR-LYT-334, FR-LYT-335). A glyph outline filled with one color or gradient
/// becomes a filled path; everything else that is inside an outline is clipped. The composite modes that need the pixels below the source
/// get an isolated layer, so that they never see the page.
/// </summary>
internal sealed class ColrRecorder
{
    // The points of all outlines that one color glyph may draw.
    private const int MaxPoints = 1 << 20;

    // COLRv1 composite modes that need no layer.
    private const int Clear = 0;
    private const int Source = 1;
    private const int Destination = 2;
    private const int SourceOver = 3;
    private const int DestinationOver = 4;

    // Those that are a clip or an opacity when one side has the same alpha everywhere in an outline.
    private const int SourceIn = 5;
    private const int DestinationIn = 6;

    private readonly FontFace _face;
    private readonly VariationCoordinates _coordinates;
    private readonly DisplayListBuilder _builder;
    private readonly CancellationToken _ct;
    private readonly Dictionary<ushort, GraphicsPath> _outlines = [];
    private int _points;

    private ColrRecorder(FontFace face, in VariationCoordinates coordinates, CancellationToken ct)
    {
        _face = face;
        _coordinates = coordinates;
        _ct = ct;
        _builder = new DisplayListBuilder(new SizeF(face.UnitsPerEm, face.UnitsPerEm));
    }

    /// <summary>Records a glyph.</summary>
    public static ColorGlyph Record(FontFace face, ColorGlyphFormats format, ColrNode root, in VariationCoordinates coordinates, CancellationToken ct)
    {
        var recorder = new ColrRecorder(face, coordinates, ct);
        RectangleF bounds = recorder.GetBounds(root, Matrix3x2.Identity);
        recorder.Draw(root, bounds);
        return new ColorGlyph(format, recorder._builder.Build(), bounds);
    }

    private GraphicsPath GetOutline(ushort glyphId)
    {
        if (_outlines.TryGetValue(glyphId, out GraphicsPath? outline))
        {
            return outline;
        }

        _ct.ThrowIfCancellationRequested();
        outline = _points > MaxPoints ? GraphicsPath.Empty : _face.GetOutline(glyphId, _coordinates).Path;
        _points += outline.PointCount;
        _outlines.Add(glyphId, outline);
        return outline;
    }

    // The area of the outlines and clip boxes; paints without bounds add nothing.
    private RectangleF GetBounds(ColrNode node, Matrix3x2 matrix)
    {
        if (!IsFinite(matrix))
        {
            return default;
        }

        switch (node)
        {
            case ColrNode.Glyph glyph:
                GraphicsPath outline = GetOutline(glyph.GlyphId);
                return outline.IsEmpty ? default : PathBounds.Compute(outline, matrix);
            case ColrNode.Transform transform:
                return GetBounds(transform.Child, transform.Matrix * matrix);
            case ColrNode.Clip clip:
                RectangleF content = GetBounds(clip.Child, Matrix3x2.Identity);
                RectangleF box = !clip.Child.IsBounded ? clip.Box : Intersect(content, clip.Box);
                return IsEmpty(box) ? default : Map(box, matrix);
            case ColrNode.Composite composite:
                return Union(GetBounds(composite.Source, matrix), GetBounds(composite.Backdrop, matrix));
            case ColrNode.Layers layers:
                RectangleF union = default;
                foreach (ColrNode item in layers.Items)
                {
                    union = Union(union, GetBounds(item, matrix));
                }

                return union;
            default:
                return default;
        }
    }

    // area is what a paint without bounds has to cover, in the current space.
    private void Draw(ColrNode node, RectangleF area)
    {
        switch (node)
        {
            case ColrNode.Layers layers:
                foreach (ColrNode item in layers.Items)
                {
                    Draw(item, area);
                }

                break;
            case ColrNode.Fill fill:
                if (!IsEmpty(area))
                {
                    _builder.FillPath(AddRectangle(area), _builder.AddPaint(fill.Content.ToPaint(Matrix3x2.Identity)));
                }

                break;
            case ColrNode.Glyph glyph:
                DrawGlyph(glyph);
                break;
            case ColrNode.Transform transform:
                if (Matrix3x2.Invert(transform.Matrix, out Matrix3x2 inverse) && IsFinite(transform.Matrix * _builder.CurrentTransform) && IsFinite(inverse))
                {
                    using BuilderScope scope = _builder.Transform(transform.Matrix);
                    Draw(transform.Child, IsEmpty(area) ? area : Map(area, inverse));
                }

                break;
            case ColrNode.Clip clip:
                if (clip.Child.IsBounded && Contains(clip.Box, GetBounds(clip.Child, Matrix3x2.Identity)))
                {
                    Draw(clip.Child, area);
                }
                else
                {
                    using BuilderScope scope = _builder.Clip(AddRectangle(clip.Box));
                    Draw(clip.Child, clip.Box);
                }

                break;
            case ColrNode.Composite composite:
                DrawComposite(composite, area);
                break;
        }
    }

    private void DrawGlyph(ColrNode.Glyph glyph)
    {
        GraphicsPath outline = GetOutline(glyph.GlyphId);
        if (outline.IsEmpty)
        {
            return;
        }

        Matrix3x2 matrix = Matrix3x2.Identity;
        ColrNode child = glyph.Child;
        while (child is ColrNode.Transform transform)
        {
            matrix = transform.Matrix * matrix;
            child = transform.Child;
        }

        PathId path = _builder.AddPath(outline);
        if (child is ColrNode.Fill fill)
        {
            if (IsFinite(matrix))
            {
                _builder.FillPath(path, _builder.AddPaint(fill.Content.ToPaint(matrix)));
            }

            return;
        }

        using BuilderScope clip = _builder.Clip(path);
        Draw(glyph.Child, outline.Bounds);
    }

    private void DrawComposite(ColrNode.Composite composite, RectangleF area)
    {
        switch (composite.Mode)
        {
            case Clear:
                break;
            case Source:
                Draw(composite.Source, area);
                break;
            case Destination:
                Draw(composite.Backdrop, area);
                break;
            case SourceOver:
                Draw(composite.Backdrop, area);
                Draw(composite.Source, area);
                break;
            case DestinationOver:
                Draw(composite.Source, area);
                Draw(composite.Backdrop, area);
                break;
            case SourceIn when TryGetMask(composite.Backdrop, out Mask mask):
                DrawMasked(composite.Source, mask, area);
                break;
            case DestinationIn when TryGetMask(composite.Source, out Mask mask):
                DrawMasked(composite.Backdrop, mask, area);
                break;
            default:
                (BlendMode blend, CompositeOperator operation) = ColrCompositeModes.Map(composite.Mode);
                using (_builder.Layer(new LayerParams(1f, isolated: true)))
                {
                    Draw(composite.Backdrop, area);
                    using BuilderScope source = _builder.Layer(new LayerParams(1f, blend, isolated: true, composite: operation));
                    Draw(composite.Source, area);
                }

                break;
        }
    }

    // Fonts write group opacity as SRC_IN with a solid paint. Without pixels of a layer every output can keep it as vectors.
    private bool TryGetMask(ColrNode node, out Mask mask)
    {
        Matrix3x2 matrix = Matrix3x2.Identity;
        GraphicsPath? outline = null;
        while (true)
        {
            switch (node)
            {
                case ColrNode.Transform transform:
                    matrix = transform.Matrix * matrix;
                    node = transform.Child;
                    break;
                case ColrNode.Glyph glyph when outline is null && IsFinite(matrix):
                    outline = PathTransform.Transform(GetOutline(glyph.GlyphId), matrix);
                    node = glyph.Child;
                    break;
                case ColrNode.Fill { Content.SolidAlpha: { } alpha }:
                    mask = new Mask(outline, alpha);
                    return true;
                default:
                    mask = default;
                    return false;
            }
        }
    }

    private void DrawMasked(ColrNode content, in Mask mask, RectangleF area)
    {
        if (mask.Alpha <= 0f || mask.Outline is { IsEmpty: true })
        {
            return;
        }

        if (mask.Outline is { } outline)
        {
            using BuilderScope clip = _builder.Clip(_builder.AddPath(outline));
            DrawMasked(content, mask with { Outline = null }, outline.Bounds);
        }
        else if (mask.Alpha < 1f)
        {
            using BuilderScope layer = _builder.Layer(new LayerParams(mask.Alpha, isolated: true));
            Draw(content, area);
        }
        else
        {
            Draw(content, area);
        }
    }

    private PathId AddRectangle(RectangleF box)
    {
        return _builder.AddPath(new PathBuilder()
            .MoveTo(new Vector2(box.Left, box.Top))
            .LineTo(new Vector2(box.Right, box.Top))
            .LineTo(new Vector2(box.Right, box.Bottom))
            .LineTo(new Vector2(box.Left, box.Bottom))
            .Close()
            .ToPath());
    }

    private static bool IsFinite(Matrix3x2 m)
    {
        return float.IsFinite(m.M11 + m.M12 + m.M21 + m.M22 + m.M31 + m.M32);
    }

    private static bool IsEmpty(RectangleF box)
    {
        return !(box.Width > 0f && box.Height > 0f && float.IsFinite(box.Left + box.Top + box.Width + box.Height));
    }

    private static bool Contains(RectangleF outer, RectangleF inner)
    {
        return IsEmpty(inner) || (inner.Left >= outer.Left && inner.Top >= outer.Top && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom);
    }

    private static RectangleF Union(RectangleF a, RectangleF b)
    {
        if (IsEmpty(a) || IsEmpty(b))
        {
            return IsEmpty(a) ? b : a;
        }

        float left = MathF.Min(a.Left, b.Left);
        float top = MathF.Min(a.Top, b.Top);
        return new RectangleF(left, top, MathF.Max(a.Right, b.Right) - left, MathF.Max(a.Bottom, b.Bottom) - top);
    }

    private static RectangleF Intersect(RectangleF a, RectangleF b)
    {
        float left = MathF.Max(a.Left, b.Left);
        float top = MathF.Max(a.Top, b.Top);
        return new RectangleF(left, top, MathF.Max(0f, MathF.Min(a.Right, b.Right) - left), MathF.Max(0f, MathF.Min(a.Bottom, b.Bottom) - top));
    }

    private static RectangleF Map(RectangleF box, Matrix3x2 matrix)
    {
        var a = Vector2.Transform(new Vector2(box.Left, box.Top), matrix);
        var b = Vector2.Transform(new Vector2(box.Right, box.Top), matrix);
        var c = Vector2.Transform(new Vector2(box.Right, box.Bottom), matrix);
        var d = Vector2.Transform(new Vector2(box.Left, box.Bottom), matrix);
        var low = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        var high = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        return new RectangleF(low.X, low.Y, high.X - low.X, high.Y - low.Y);
    }

    // The alpha that a node has in an outline, or everywhere when that is null.
    private readonly record struct Mask(GraphicsPath? Outline, float Alpha);
}
