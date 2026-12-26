// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>The shape that a page of the kind <see cref="ScenePageKind.ShapeImage"/> shows.</summary>
internal sealed record ShapePageContent(Shape Shape, ShapePageOptions Options)
{
    /// <summary>Gets the one paragraph of the shape that the page shows, or <see langword="null"/> for the shape.</summary>
    internal Paragraph? Paragraph { get; init; }
}

/// <summary>
/// Builds the page of one shape with its descendants (FR-SCN-380 to FR-SCN-383, FR-SCN-387, FR-SCN-388). The shape is drawn as on its slide; only the matrices
/// of the shapes differ, so that metrics, links and effects are in the points of the page.
/// </summary>
internal static class ShapeImagePageBuilder
{
    internal static ScenePage Build(PageBuildRequest request, ShapePageContent content, SceneComponents components, CancellationToken ct)
    {
        (Shape shape, ShapePageOptions options) = content;
        Matrix3x2 turn = options.OwnArea is not null ? ShapePageTransforms.GetOwnSpace(shape, components.Transforms)
            : options.ApplyRotation ? Matrix3x2.Identity
            : ShapePageTransforms.GetUpright(shape, components.Transforms);
        components = components with
        {
            Comments = null,
            CommentMarkers = null,
            Filter = new RootFilter(shape, components.Filter),
        };

        SizeF slideSize = PageGeometry.GetSize(request);
        RectangleF area = options.OwnArea is { } own ? own
            : options.Bounds == ShapeImageBounds.Slide
            ? new RectangleF(0, 0, slideSize.Width, slideSize.Height)
            : GetArea(request, content, components with { Transforms = new ShapePageTransforms(components.Transforms, request.Source, turn) }, ct);
        var toPage = Matrix3x2.CreateTranslation(-area.X, -area.Y);
        components = components with { Transforms = new ShapePageTransforms(components.Transforms, request.Source, turn * toPage) };

        ColorF? color = options.IncludeBackground ? SceneBuilder.GetPageColor(components, request) : null;
        var size = new SizeF(area.Width, area.Height);
        var page = new PageBuildState(request, components, SceneBuilder.CreateBuilder(request, size, color), ct) { SlideToPage = toPage };
        using (EmissionScope.Open(page.Builder))
        {
            components.PageStructure?.Open(page);
            if (options.IncludeBackground)
            {
                SceneBuilder.RunStage(components.Background, (stage, state) => EmitBackground(stage, state, size), DiagnosticDescriptors.ElementEmissionFailed, "background", page);
            }

            if (options.Bounds == ShapeImageBounds.Frame)
            {
                PushClip(page.Builder, size);
            }

            // What is around the shape on the slide is not here to make it an artifact.
            if (page.Options.Structure == StructureMode.Tagged && StructureContext.IsInArtifact(shape, page))
            {
                page.Builder.BeginArtifact(ArtifactKind.Layout);
            }

            new ShapeTreeWalker(components).Walk([shape], page, skipPlaceholders: false);
        }

        return SceneBuilder.Finish(page);
    }

    private static void EmitBackground(IBackgroundEmitter background, PageBuildState page, SizeF size)
    {
        if (page.SlideToPage.IsIdentity)
        {
            background.Emit(page);
            return;
        }

        PushClip(page.Builder, size);
        page.Builder.PushTransform(page.SlideToPage);
        background.Emit(page);
        page.Builder.PopTransform();
        page.Builder.PopClip();
    }

    private static void PushClip(DisplayListBuilder builder, SizeF size)
    {
        builder.PushClip(builder.AddPath(TableScene.GetRectangle(size)));
    }

    // The part of the slide, with the shape turned back when that is asked for, that the page shows.
    private static RectangleF GetArea(PageBuildRequest request, ShapePageContent content, SceneComponents components, CancellationToken ct)
    {
        // The shape is measured again when it is drawn, which reports what is wrong with it.
        PageBuildState measuring = new PageBuildState(request, components, SceneBuilder.CreateBuilder(request, default, null), ct).Detach();
        var element = new ElementContext(measuring, content.Shape);
        RectangleF area = VisualBounds.GetBox(element);
        if (content.Options.Bounds != ShapeImageBounds.Frame)
        {
            try
            {
                RectangleF bounds = content.Options.Bounds == ShapeImageBounds.Shape ? element.Bounds.Geometry : element.Bounds.Visual;
                area = bounds.IsFinite ? bounds : area;
            }
            catch (Exception exception) when (measuring.IsDrawingFailure(exception))
            {
                // The frame is known for every shape.
            }
        }

        // A page has an area, also that of a level line.
        return area.Inflate(area.Width > 0 ? 0 : 0.5f, area.Height > 0 ? 0 : 0.5f);
    }

    /// <summary>Draws the shape that was asked for also when it is hidden, as hidden slides are; its hidden descendants are left out.</summary>
    private sealed class RootFilter(Shape root, IShapeFilter? next) : IShapeFilter
    {
        public bool IsDrawn(Shape shape, PageBuildState page)
        {
            return (shape.IsHidden && ReferenceEquals(shape, root)) || next?.IsDrawn(shape, page) != false;
        }
    }
}
