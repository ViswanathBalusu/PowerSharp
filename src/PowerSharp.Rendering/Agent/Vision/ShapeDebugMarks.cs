// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Vision;

/// <summary>
/// The debug marks of the shapes of a slide (spec 09 RR-SHP-018): a dot for each connection site, a diamond for each adjust handle and a line across the
/// slide for each smart guide that a top-level shape already lies on with another shape or the slide.
/// </summary>
/// <param name="slide">The slide.</param>
/// <param name="below">The overlay of the caller, which is drawn first, or <see langword="null"/>.</param>
internal sealed class ShapeDebugMarks(Slide slide, ISceneOverlay? below) : ISceneOverlay
{
    private const float Dot = 2.5f;
    private const float Diamond = 3.5f;
    private const float GuideWidth = 0.5f;

    // A page with more shapes than this gets no guides: each shape is compared with every other.
    private const int MaxGuideShapes = 500;

    private const float EmuPerPoint = Length.EmuPerPoint;

    /// <inheritdoc/>
    public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
    {
        below?.Render(builder, metrics, page);
        DrawGuides(builder);
        PaintId sites = builder.AddPaint(new SolidPaint(new ColorF(0.82f, 0.1f, 0.1f, 1)));
        PaintId handles = builder.AddPaint(new SolidPaint(new ColorF(1, 0.8f, 0, 1)));
        var dots = new PathBuilder();
        var diamonds = new PathBuilder();
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            if (shape.IsHidden)
            {
                continue;
            }

            ShapeTransform transform = shape.GetLocalToSlideTransform();
            EvaluatedGeometry geometry = GeometryEvaluator.Evaluate(shape.CurrentGeometry, transform.LocalSize.Width, transform.LocalSize.Height);
            foreach (EvaluatedConnectionSite site in geometry.ConnectionSites)
            {
                Vector2 at = OnSlide(transform, site.X, site.Y);
                MarkOverlay.AddRectangle(dots, at.X - Dot, at.Y - Dot, 2 * Dot, 2 * Dot, Dot);
            }

            foreach (EvaluatedHandle handle in geometry.Handles)
            {
                Vector2 at = OnSlide(transform, handle.X, handle.Y);
                _ = diamonds.MoveTo(at - new Vector2(0, Diamond)).LineTo(at + new Vector2(Diamond, 0))
                    .LineTo(at + new Vector2(0, Diamond)).LineTo(at - new Vector2(Diamond, 0)).Close();
            }
        }

        Fill(builder, dots, sites);
        Fill(builder, diamonds, handles);
    }

    private static void Fill(DisplayListBuilder builder, PathBuilder path, PaintId paint)
    {
        var built = path.ToPath();
        if (!built.IsEmpty)
        {
            builder.FillPath(builder.AddPath(built), paint);
        }
    }

    private static Vector2 OnSlide(in ShapeTransform transform, double x, double y)
    {
        (double slideX, double slideY) = transform.TransformPoint(x, y);
        return new Vector2((float)(slideX / EmuPerPoint), (float)(slideY / EmuPerPoint));
    }

    private void DrawGuides(DisplayListBuilder builder)
    {
        if (slide.Shapes.Shapes.Count > MaxGuideShapes || slide.Presentation is not { } presentation)
        {
            return;
        }

        SlideSize size = presentation.SlideSize;
        var lines = new SortedSet<(GuideAxis Axis, long Coordinate)>();
        foreach (Shape shape in slide.Shapes.Shapes)
        {
            if (shape.IsHidden)
            {
                continue;
            }

            var guides = SmartGuides.Collect(slide.Shapes.Shapes, [shape], new Primitives.Geometry.Size2D(size.Width, size.Height));
            GuideRect bounds = SmartGuides.BoundsOf(shape);
            foreach (GuideAxis axis in (ReadOnlySpan<GuideAxis>)[GuideAxis.X, GuideAxis.Y])
            {
                foreach (GuideLines line in (ReadOnlySpan<GuideLines>)[GuideLines.Low, GuideLines.Center, GuideLines.High])
                {
                    long at = bounds.Line(axis, line);
                    if (guides.Index(axis).Nearest(at, 0, -1) is not null)
                    {
                        _ = lines.Add((axis, at));
                    }
                }
            }
        }

        var path = new PathBuilder();
        float width = size.Width.Emu / EmuPerPoint;
        float height = size.Height.Emu / EmuPerPoint;
        foreach ((GuideAxis axis, long coordinate) in lines)
        {
            float at = coordinate / EmuPerPoint;
            _ = axis == GuideAxis.X ? path.MoveTo(new(at, 0)).LineTo(new(at, height)) : path.MoveTo(new(0, at)).LineTo(new(width, at));
        }

        var built = path.ToPath();
        if (!built.IsEmpty)
        {
            PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0.9f, 0.2f, 0.7f, 1)));
            builder.StrokePath(builder.AddPath(built), builder.AddStroke(new StrokeStyle(GuideWidth, StrokeCap.Flat, StrokeJoin.Miter)), paint);
        }
    }
}
