// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Tags;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Diagnostics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

// Slide, section and summary zooms (spec 15 RR-MED-007 to 009 and 017, spec 24 FR-SCN-235): the stored image with the outline and effects of the frame,
// or with live previews the target itself, and a link to the target.
internal sealed class ZoomRenderer : IElementPart
{
    public void Emit(ElementContext element)
    {
        switch (element.Shape)
        {
            case SlideZoomFrame zoom:
                Draw(element, element.Transform, element.Size, zoom.Image, zoom.FormatOrNull, zoom.IsStale ? null : zoom.Target, zoom.ShowBackground, zoom.IsStale);
                break;
            case SectionZoomFrame zoom:
                Draw(element, element.Transform, element.Size, zoom.Image, zoom.FormatOrNull, zoom.IsStale ? null : First(zoom.Target), zoom.ShowBackground, zoom.IsStale);
                break;
            case SummaryZoomFrame summary:
                foreach (SummaryZoomItem item in summary.Items)
                {
                    element.Page.CancellationToken.ThrowIfCancellationRequested();
                    Rect2D bounds = item.Bounds;
                    var size = new SizeF((float)bounds.Width.ToPoints(), (float)bounds.Height.ToPoints());
                    Matrix3x2 place = Matrix3x2.CreateTranslation((float)bounds.X.ToPoints(), (float)bounds.Y.ToPoints()) * element.Transform;
                    Draw(element, place, size, item.Image, item.FormatOrNull, item.IsStale ? null : First(item.Target), item.ShowBackground, item.IsStale);
                }

                break;
            default:
                break;
        }
    }

    private static Slide? First(Section section)
    {
        return section.Slides.Count > 0 ? section.Slides[0] : null;
    }

    private static void Draw(ElementContext frame, Matrix3x2 transform, SizeF size, PictureFill? image, ShapeFormat? format, Slide? target, bool showBackground, bool isStale)
    {
        PageBuildState page = frame.Page;
        if (isStale)
        {
            page.ReportOnce(PowerSharp.Diagnostics.DiagnosticDescriptors.ZoomTargetMissing, frame.Ref, frame.Ref);
        }

        bool isLive = target is not null && page.Options.RenderZoomTargetsLive && CanDrawLive(page, target);
        var shape = new AutoShape();
        if (!isLive && image is not null)
        {
            shape.Format.Fill = image.Mode is null ? image with { Mode = new StretchMode(null) } : image;
        }

        if (format is not null)
        {
            shape.Format.Line = format.Line;
            shape.Format.Effects = format.Effects;
        }

        ElementContext zoom = ObjectPlaceholders.Detached(frame, shape, transform, size);
        SceneComponents components = page.Components;
        using (EmissionScope.Open(page.Builder))
        {
            components.Effects?.Open(zoom);
            components.Effects?.OpenShape(zoom);
            if (isLive)
            {
                DrawTarget(zoom, target!, showBackground);
            }
            else if (image is null || image.Blip is { Image: null, Link: null })
            {
                if (!FrameFallbackChain.TryDraw(frame))
                {
                    MissingImageEmitter.Emit(zoom);
                }
            }
            else
            {
                Run(components.Fill, zoom);
            }

            if (format?.Line is not null)
            {
                Run(components.Line, zoom);
            }
        }

        if (target is not null && page.Options.EmitLinks && frame.Shape.ClickAction is null && page.Request.Output.TryFind(target, out int index))
        {
            using BuilderScope place = page.Builder.Transform(transform);
            LinkRegionEmitter.Emit(page.Builder, LinkRegionEmitter.GetPath([new RectangleF(0, 0, size.Width, size.Height)]), LinkTarget.ToPage(index, null));
        }
    }

    private static void Run(IElementPart? part, ElementContext element)
    {
        using var scope = EmissionScope.Open(element.Builder);
        part?.Emit(element);
    }

    // Targets are drawn live to the depth of the limits and never inside themselves.
    private static bool CanDrawLive(PageBuildState page, Slide target)
    {
        PageBuildRequest request = page.Request;
        if (request.ZoomPath.Count < page.Options.Limits.MaxZoomDepth
            && !ReferenceEquals(target, request.Source)
            && !request.ZoomPath.Contains(target, ReferenceEqualityComparer.Instance))
        {
            return true;
        }

        page.ReportOnce(DiagnosticDescriptors.ZoomDepthCut, "slide " + target.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return false;
    }

    // The page of the target as a nested display list, stretched over the zoom as its stored image would be.
    private static void DrawTarget(ElementContext zoom, Slide target, bool showBackground)
    {
        PageBuildState page = zoom.Page;
        var reference = new PageRef(ScenePageKind.Slide, target.Index, ElementRef.Of(target));
        SizeF slide = PageGeometry.GetSize(page.Snapshot, reference);
        if (slide.Width <= 0 || slide.Height <= 0 || zoom.Size.Width <= 0 || zoom.Size.Height <= 0 || page.Request.Source is not Slide source)
        {
            return;
        }

        var request = new PageBuildRequest(page.Snapshot.ForSlideImages, page.Request.Caches, reference, target)
        {
            Output = page.Request.Output,
            ZoomPath = [.. page.Request.ZoomPath, source],
            OmitBackground = !showBackground,
        };
        ScenePage image = new SceneBuilder(page.Components).Build(request, page.CancellationToken);
        page.ZoomDepth = Math.Max(page.ZoomDepth, image.ZoomDepth + 1);
        DisplayListBuilder builder = page.Builder;
        Matrix3x2 matrix = Matrix3x2.CreateScale(zoom.Size.Width / slide.Width, zoom.Size.Height / slide.Height) * zoom.Transform;
        PathId outline = builder.AddPath(new PathBuilder()
            .MoveTo(Vector2.Transform(Vector2.Zero, matrix))
            .LineTo(Vector2.Transform(new Vector2(slide.Width, 0), matrix))
            .LineTo(Vector2.Transform(new Vector2(slide.Width, slide.Height), matrix))
            .LineTo(Vector2.Transform(new Vector2(0, slide.Height), matrix))
            .Close()
            .ToPath());
        using BuilderScope clip = builder.Clip(outline, FillRule.NonZero);
        if (image.DisplayList.Background is { } color)
        {
            builder.FillPath(outline, builder.AddPaint(new SolidPaint(color)));
        }

        builder.DrawList(builder.ImportSubList(image.DisplayList), matrix);
    }
}
