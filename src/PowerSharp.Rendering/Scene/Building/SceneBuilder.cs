// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Builds the scene of a page from the model (spec 24 section 3.2): page size and color, background, master, layout, content, comments, metrics, overlay.
/// </summary>
/// <remarks>What draws the parts is registered in <see cref="SceneComponents"/>.</remarks>
internal sealed class SceneBuilder : ISceneBuilder
{
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);

    private readonly SceneComponents _components;
    private readonly SlidePageComposer _composer;
    private readonly PagePartBuilder _parts;

    internal SceneBuilder(SceneComponents components)
    {
        _components = components;
        _composer = new SlidePageComposer(new ShapeTreeWalker(components));
        _parts = new PagePartBuilder(components);
    }

    internal static SceneBuilder Instance { get; } = new(SceneComponents.Default);

    /// <inheritdoc/>
    public ScenePage Build(PageBuildRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Shape is { } shape)
        {
            return shape.Paragraph is { } paragraph
                ? ParagraphImageBuilder.Build(request, shape.Shape, paragraph, _components, ct)
                : ShapeImagePageBuilder.Build(request, shape, _components, ct);
        }

        if (request.Part is { } part)
        {
            return _parts.Build(request, part, ct);
        }

        return request is { Page.Kind: ScenePageKind.Slide, Slide: { } slide, ZoomPath.Count: 0, Animation: null } && request.Snapshot.KeepsSlides
            ? request.Caches.SharedSubLists.GetSlide(slide, request.Output, () => BuildPage(request, ct))
            : BuildPage(request, ct);
    }

    private ScenePage BuildPage(PageBuildRequest request, CancellationToken ct)
    {
        DisplayListBuilder builder = CreateBuilder(request, PageGeometry.GetPageSize(request), Omits(request) ? null : GetPageColor(_components, request));
        var page = new PageBuildState(request, _components, builder, ct);
        _components.PageStructure?.Open(page);
        RunStage(Omits(request) ? null : _components.Background, static (stage, page) => stage.Emit(page), DiagnosticDescriptors.ElementEmissionFailed, "background", page);
        _composer.Compose(page);
        ObjectFrameRenderer.EmitControls(page);
        RunStage(_components.Comments, static (stage, page) => stage.Run(page), DiagnosticDescriptors.ElementEmissionFailed, "comments", page);
        RunStage(_components.CommentMarkers, static (stage, page) => stage.Run(page), DiagnosticDescriptors.ElementEmissionFailed, "comment markers", page);
        return Finish(page);
    }

    private static bool Omits(PageBuildRequest request)
    {
        return request.OmitBackground || request.Snapshot.Options.OmitBackground;
    }

    /// <summary>Gets the color of a page behind its background.</summary>
    internal static ColorF? GetPageColor(SceneComponents components, PageBuildRequest request)
    {
        return components.Background is { } background ? background.GetPageColor(request) : s_white;
    }

    internal static DisplayListBuilder CreateBuilder(PageBuildRequest request, SizeF size, ColorF? color)
    {
        SessionSnapshot snapshot = request.Snapshot;
        return BuilderPool.Shared.Rent(
            size,
            PageGeometry.GetInfo(request),
            color,
            snapshot.Reporter,
            commandBudget: Math.Min(snapshot.Options.Limits.MaxCommandsPerPage, ResourceLimits.Server.MaxDisplayListCommands));
    }

    /// <summary>Draws the overlay over the content of a page, which gets the final metrics, and closes the page.</summary>
    internal static ScenePage Finish(PageBuildState page)
    {
        RunStage(page.Components.Metrics, static (stage, page) => stage.Run(page), DiagnosticDescriptors.ElementEmissionFailed, "metrics", page);
        RunStage(page.Components.Overlay, static (stage, page) => stage.Run(page), DiagnosticDescriptors.ContributorFallback, "overlay", page);
        _ = page.Budget.IsCommandBudgetSpent();
        page.Builder.CloseScopesTo(0);
        DisplayList list = page.Builder.Build();
        BuilderPool.Shared.Return(page.Builder);
        ChartVectorGuard.Verify(list, page.Charts);
        return new ScenePage(page.Request.Page, list, page.Metrics) { DroppedLinks = page.DroppedLinks, Texts = page.Texts, ZoomDepth = page.ZoomDepth };
    }

    internal static void RunStage<T>(T? stage, Action<T, PageBuildState> run, DiagnosticDescriptor onFailure, string name, PageBuildState page)
        where T : class
    {
        if (stage is null)
        {
            return;
        }

        page.CancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var scope = EmissionScope.Open(page.Builder);
            run(stage, page);
            scope.AssertBalanced();
        }
        catch (Exception exception) when (page.IsDrawingFailure(exception))
        {
            if (onFailure == DiagnosticDescriptors.ContributorFallback)
            {
                page.ReportFallback(name, name, exception: exception);
            }
            else
            {
                page.ReportOnce(onFailure, name);
            }
        }
    }
}
