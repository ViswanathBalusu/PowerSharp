// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>
/// Turns lines of text into freeforms with the outlines of their glyphs (T31.17.08, spec 31 FR-IMP-321). A freeform has one fill, so the parts of a line with
/// another paint are freeforms of their own.
/// </summary>
/// <param name="attributes">The formats of the characters.</param>
/// <param name="paint">Makes the fills.</param>
/// <param name="toSlide">The matrix from page space to slide points.</param>
/// <param name="limits">The limits.</param>
/// <param name="guard">Receives PS3120, and checks for cancellation.</param>
internal sealed class OutlineText(RunAttributes attributes, TextPaint paint, PdfMatrix toSlide, PdfImportLimits limits, LimitGuard guard)
{
    // Glyphs of Type 3 fonts can show glyphs of such fonts.
    private const int MaxDepth = 4;

    private readonly FillRuleNormalizer _rules = new(new PathOperations(guard, limits), guard);

    // Whether the parts of a glyph lie over each other.
    private readonly Dictionary<(PdfFont Font, uint Glyph), bool> _overlaps = [];

    /// <summary>Makes the freeforms of a line.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The freeforms; none when its glyphs draw nothing.</returns>
    public IReadOnlyList<TextItem> Create(TextLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        List<TextItem> items = [];
        List<GlyphBox> part = [];
        RunStyle? current = null;
        foreach (GlyphBox glyph in line.Glyphs)
        {
            guard.Tick();
            RunStyle? style = glyph.IsSpace ? current : attributes.GetStyle(line, glyph);
            if (current is not null && style is not null && !HasSamePaint(current, style))
            {
                Add();
            }

            current = style;
            part.Add(glyph);
        }

        Add();
        return items;

        void Add()
        {
            if (current is not null && CreateItem(part, current, line.Frame) is { } item)
            {
                items.Add(item);
            }

            part = [];
        }
    }

    private static bool HasSamePaint(RunStyle first, RunStyle second)
    {
        return first.Fill == second.Fill && first.Alpha == second.Alpha && first.Stroke == second.Stroke;
    }

    private OutlineItem? CreateItem(List<GlyphBox> glyphs, RunStyle style, TextFrame frame)
    {
        List<PdfPath> paths = [];
        PdfRectangle bounds = default;
        foreach (GlyphBox glyph in glyphs)
        {
            var box = new PdfRectangle(glyph.Start, glyph.Top, glyph.InkEnd, glyph.Bottom);
            bounds = ReferenceEquals(glyph, glyphs[0]) ? box
                : new PdfRectangle(Math.Min(bounds.X0, box.X0), Math.Min(bounds.Y0, box.Y0), Math.Max(bounds.X1, box.X1), Math.Max(bounds.Y1, box.Y1));
            if (glyph.Index >= 0)
            {
                AddGlyph(paths, glyph.Mark, glyph.Mark.Glyphs[glyph.Index], toSlide, 0);
            }
        }

        if (paths.Count == 0)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfGeometryApproximated);
            return null;
        }

        string text = string.Concat(glyphs.Select(static glyph => glyph.Text)).Trim();
        return new OutlineItem(glyphs, text, paths, paint.CreateFill(style, bounds, frame), paint.CreateOutline(style, bounds, frame));
    }

    private void AddGlyph(List<PdfPath> paths, TextMark mark, in TextGlyph glyph, in PdfMatrix toSpace, int depth)
    {
        PdfMatrix matrix = mark.GetGlyphMatrix(glyph) * toSpace;
        if (glyph.Drawing is not { } drawing)
        {
            if (glyph.GlyphId < mark.Font.Face.GlyphCount && Transform(mark, glyph.GlyphId, matrix) is { } outline)
            {
                paths.Add(outline);
            }

            return;
        }

        foreach (PageMark part in drawing.Marks)
        {
            switch (part)
            {
                case PathMark { Fill: not null, Clip: null } path:
                    paths.Add(_rules.Normalize(PathConverter.Transform(path.Path, matrix), path.Rule));
                    break;
                case TextMark text when depth < MaxDepth:
                    foreach (TextGlyph inner in text.Glyphs)
                    {
                        AddGlyph(paths, text, inner, matrix, depth + 1);
                    }

                    break;
                default:
                    guard.Aggregator?.Report(DiagnosticDescriptors.PdfGeometryApproximated);
                    break;
            }
        }
    }

    // A glyph as a path of lines and cubic curves in slide points.
    private PdfPath? Transform(TextMark mark, uint glyph, in PdfMatrix matrix)
    {
        Path outline = mark.Font.Face.GetOutline(glyph);
        if (outline.IsEmpty)
        {
            return null;
        }

        ImmutableArray<PdfPathVerb>.Builder verbs = ImmutableArray.CreateBuilder<PdfPathVerb>(outline.Verbs.Length);
        ImmutableArray<PdfPoint>.Builder points = ImmutableArray.CreateBuilder<PdfPoint>(outline.Points.Length);
        int next = 0;
        foreach (PathVerb verb in outline.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    verbs.Add(PdfPathVerb.Move);
                    points.Add(Next(matrix));
                    break;
                case PathVerb.LineTo:
                    verbs.Add(PdfPathVerb.Line);
                    points.Add(Next(matrix));
                    break;
                case PathVerb.QuadTo:
                    // The same curve as a cubic one, whose control points are two thirds of the way to the one of the quadratic.
                    PdfPoint start = points[^1];
                    PdfPoint control = Next(matrix);
                    PdfPoint end = Next(matrix);
                    verbs.Add(PdfPathVerb.Cubic);
                    points.Add(new PdfPoint(start.X + (2 * (control.X - start.X) / 3), start.Y + (2 * (control.Y - start.Y) / 3)));
                    points.Add(new PdfPoint(end.X + (2 * (control.X - end.X) / 3), end.Y + (2 * (control.Y - end.Y) / 3)));
                    points.Add(end);
                    break;
                case PathVerb.CubicTo:
                    verbs.Add(PdfPathVerb.Cubic);
                    points.Add(Next(matrix));
                    points.Add(Next(matrix));
                    points.Add(Next(matrix));
                    break;
                default:
                    verbs.Add(PdfPathVerb.Close);
                    break;
            }
        }

        var path = new PdfPath(verbs.ToImmutable(), points.ToImmutable());
        if (!_overlaps.TryGetValue((mark.Font, glyph), out bool overlaps))
        {
            overlaps = !ReferenceEquals(_rules.Normalize(path, PdfFillRule.NonZero), path);
            _overlaps.Add((mark.Font, glyph), overlaps);
        }

        return overlaps ? _rules.Normalize(path, PdfFillRule.NonZero) : path;

        PdfPoint Next(in PdfMatrix matrix)
        {
            Vector2 point = outline.Points[next++];
            return matrix.Transform(point.X, point.Y);
        }
    }

    // Each glyph is a path of its own: shapes are filled with the even-odd rule, which would make holes where glyphs of one path overlap.
    private static CustomGeometry Build(List<PdfPath> paths, PdfRectangle bounds)
    {
        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder();
        foreach (PdfPath path in paths)
        {
            _ = builder.BeginPath(PageToSlideTransform.ToEmu(bounds.Width), PageToSlideTransform.ToEmu(bounds.Height));
            int next = 0;
            foreach (PdfPathVerb verb in path.Verbs)
            {
                switch (verb)
                {
                    case PdfPathVerb.Move:
                        _ = builder.MoveTo(X(next), Y(next));
                        next++;
                        break;
                    case PdfPathVerb.Line:
                        _ = builder.LineTo(X(next), Y(next));
                        next++;
                        break;
                    case PdfPathVerb.Cubic:
                        _ = builder.CubicBezierTo(X(next), Y(next), X(next + 1), Y(next + 1), X(next + 2), Y(next + 2));
                        next += 3;
                        break;
                    default:
                        _ = builder.Close();
                        break;
                }
            }

            _ = builder.EndPath();

            Length X(int index)
            {
                return PageToSlideTransform.ToEmu(path.Points[index].X - bounds.X0);
            }

            Length Y(int index)
            {
                return PageToSlideTransform.ToEmu(path.Points[index].Y - bounds.Y0);
            }
        }

        return builder.Build();
    }

    private static PdfRectangle GetBounds(List<PdfPath> paths)
    {
        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;
        foreach (PdfPoint point in paths.SelectMany(static path => path.Points))
        {
            left = Math.Min(left, point.X);
            top = Math.Min(top, point.Y);
            right = Math.Max(right, point.X);
            bottom = Math.Max(bottom, point.Y);
        }

        return new PdfRectangle(left, top, right, bottom);
    }
    private sealed class OutlineItem(List<GlyphBox> glyphs, string text, List<PdfPath> paths, Fill fill, LineProperties? line)
        : TextItem(glyphs.Min(static glyph => glyph.Order), text, glyphs)
    {
        public override PdfRectangle Bounds { get; } = GetBounds(paths);

        public override Shape AddTo(ShapeCollection shapes)
        {
            ArgumentNullException.ThrowIfNull(shapes);
            PdfRectangle bounds = Bounds;
            AutoShape shape = shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(
                PageToSlideTransform.ToEmu(bounds.X0), PageToSlideTransform.ToEmu(bounds.Y0), PageToSlideTransform.ToEmu(bounds.Width), PageToSlideTransform.ToEmu(bounds.Height)));
            SetName(shape, "Freeform");
            shape.Geometry = Build(paths, bounds);
            shape.Format.Fill = fill;
            shape.Format.Line = line ?? new LineProperties(fill: Fill.None);
            shape.AltText = Text;
            return shape;
        }
    }
}
