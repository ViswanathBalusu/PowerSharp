// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws a slide inside another page: in the slide image placeholder of a notes page (FR-SCN-280) and in the places of a handout (FR-SCN-322). The commands are
/// those of the page of the slide, never a raster image (FR-SCN-326, RR-SCN-009).
/// </summary>
internal sealed class SlideImageEmitter : IElementPart
{
    public void Emit(ElementContext element)
    {
        if (!IsSlideImage(element) || element.Page.Request.Slide is not { } slide)
        {
            return;
        }

        PageBuildState page = element.Page;
        using BuilderScope transform = page.Builder.Transform(element.Transform);
        if (Draw(page, slide, new RectangleF(0, 0, element.Size.Width, element.Size.Height)) is { } matrix)
        {
            page.SlideImageTransform = matrix * element.Transform;
        }
    }

    /// <summary>Tells whether a shape is the place of the slide on a notes page.</summary>
    internal static bool IsSlideImage(ElementContext element)
    {
        return element.Page.Request.Page.Kind == ScenePageKind.NotesPage && element.Shape.Placeholder is { Type: PlaceholderType.SlideImage };
    }

    /// <summary>Draws a slide as large as it fits into a rectangle, in its middle, and cuts what leaves the slide.</summary>
    /// <returns>The matrix from the slide to the current space, or <see langword="null"/> for a rectangle without an area.</returns>
    internal static Matrix3x2? Draw(PageBuildState page, Slide slide, RectangleF area)
    {
        var slidePage = new PageRef(ScenePageKind.Slide, slide.Index, ElementRef.Of(slide));
        SizeF size = PageGeometry.GetSize(page.Snapshot, slidePage);
        if (GetMatrix(size, area) is not { } matrix)
        {
            return null;
        }

        var request = new PageBuildRequest(page.Snapshot.ForSlideImages, page.Request.Caches, slidePage, slide) { Output = page.Request.Output };
        ScenePage image = new SceneBuilder(page.Components).Build(request, page.CancellationToken);
        page.DroppedLinks.AddRange(image.DroppedLinks);
        DisplayList list = image.DisplayList;
        DisplayListBuilder builder = page.Builder;
        PathId outline = builder.AddPath(new PathBuilder()
            .MoveTo(Vector2.Transform(Vector2.Zero, matrix))
            .LineTo(Vector2.Transform(new Vector2(size.Width, 0), matrix))
            .LineTo(Vector2.Transform(new Vector2(size.Width, size.Height), matrix))
            .LineTo(Vector2.Transform(new Vector2(0, size.Height), matrix))
            .Close()
            .ToPath());
        if (list.Background is { } color)
        {
            builder.FillPath(outline, builder.AddPaint(new SolidPaint(color)));
        }

        using BuilderScope clip = builder.Clip(outline, FillRule.NonZero);
        builder.DrawList(builder.ImportSubList(list), matrix);
        return matrix;
    }

    /// <summary>Gets the matrix that fits a slide into a rectangle and centers it.</summary>
    internal static Matrix3x2? GetMatrix(SizeF slide, RectangleF area)
    {
        float scale = Math.Min(area.Width / slide.Width, area.Height / slide.Height);
        return float.IsFinite(scale) && scale > 0
            ? new Matrix3x2(scale, 0, 0, scale, area.X + ((area.Width - (slide.Width * scale)) / 2), area.Y + ((area.Height - (slide.Height * scale)) / 2))
            : null;
    }
}
