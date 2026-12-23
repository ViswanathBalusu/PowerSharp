// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Graphics.Building;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>Builds pages with a part of a slide, with the emitters that draw whole slides.</summary>
internal sealed class PagePartBuilder
{
    private readonly SceneComponents _components;
    private readonly ElementEmitter _whole;
    private readonly ElementEmitter _withoutText;

    internal PagePartBuilder(SceneComponents components)
    {
        // What lies over a page is drawn over the frame, not over each of its parts.
        _components = components with { Overlay = null };
        _whole = new ElementEmitter(_components);
        _withoutText = new ElementEmitter(_components with { Text = new Nothing() });
    }

    internal ScenePage Build(PageBuildRequest request, PagePart part, CancellationToken ct)
    {
        bool isSurroundings = part.Content == PagePartContent.Surroundings;
        DisplayListBuilder builder = SceneBuilder.CreateBuilder(request, PageGeometry.GetPageSize(request), isSurroundings ? SceneBuilder.GetPageColor(_components, request) : null);
        var page = new PageBuildState(request, _components, builder, ct);
        if (isSurroundings && request.Slide is { } slide)
        {
            SceneBuilder.RunStage(_components.Background, static (stage, page) => stage.Emit(page), DiagnosticDescriptors.ElementEmissionFailed, "background", page);
            new SlidePageComposer(new ShapeTreeWalker(_components)).ComposeInherited(slide, page);
        }
        else if (part.Shape is { } shape && _components.Filter?.IsDrawn(shape, page) != false && page.Budget.TryTakeShape())
        {
            using AnimatedSceneBuilder.OwnShapesScope? own = page.Animation?.OpenOwnShapes();
            var element = new ElementContext(page, shape, part.Look);
            if (part.Content == PagePartContent.Text)
            {
                SceneBuilder.RunStage(_components.Text, (stage, _) => stage.Emit(element), DiagnosticDescriptors.ElementEmissionFailed, element.Ref, page);
            }
            else
            {
                (part.Content == PagePartContent.Shape ? _whole : _withoutText).Emit(element);
            }

            if (part.ReportsModelTurn)
            {
                page.ReportOnce(DiagnosticDescriptors.ThreeDModelOrInkEffect, element.Ref, element.Ref);
            }
        }

        return SceneBuilder.Finish(page);
    }

    private sealed class Nothing : IElementPart
    {
        public void Emit(ElementContext element)
        {
        }
    }
}