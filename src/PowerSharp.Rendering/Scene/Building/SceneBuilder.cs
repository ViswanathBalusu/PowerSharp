// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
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

    internal SceneBuilder(SceneComponents components)
    {
        _components = components;
        _composer = new SlidePageComposer(new ShapeTreeWalker(components));
    }

    internal static SceneBuilder Instance { get; } = new(SceneComponents.Default);

    /// <inheritdoc/>
    public ScenePage Build(PageBuildRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SessionSnapshot snapshot = request.Snapshot;
        PageInfo info = PageGeometry.GetInfo(snapshot, request.Page, request.Source);
        SizeF size = PageGeometry.GetPageSize(snapshot, request.Page);
        ColorF? color = _components.Background is { } background ? background.GetPageColor(request) : s_white;
        var builder = new DisplayListBuilder(size, info, color, snapshot.Reporter)
        {
            CommandBudget = Math.Min(snapshot.Options.Limits.MaxCommandsPerPage, ResourceLimits.Server.MaxDisplayListCommands),
        };
        var page = new PageBuildState(request, _components, builder, ct);
        using var pageScope = EmissionScope.Open(builder);
        _components.PageStructure?.Open(page);
        RunStage(_components.Background, static (stage, page) => stage.Emit(page), DiagnosticDescriptors.ElementEmissionFailed, "background", page);
        _composer.Compose(page);
        RunStage(_components.Comments, static (stage, page) => stage.Run(page), DiagnosticDescriptors.ElementEmissionFailed, "comments", page);
        RunStage(_components.CommentMarkers, static (stage, page) => stage.Run(page), DiagnosticDescriptors.ElementEmissionFailed, "comment markers", page);

        // The overlay gets the final metrics.
        RunStage(_components.Metrics, static (stage, page) => stage.Run(page), DiagnosticDescriptors.ElementEmissionFailed, "metrics", page);
        RunStage(_components.Overlay, static (stage, page) => stage.Run(page), DiagnosticDescriptors.ContributorFallback, "overlay", page);
        _ = page.Budget.IsCommandBudgetSpent();
        pageScope.Dispose();
        return new ScenePage(request.Page, builder.Build(), page.Metrics) { Links = page.LinkAreas };
    }

    private static void RunStage<T>(T? stage, Action<T, PageBuildState> run, DiagnosticDescriptor onFailure, string name, PageBuildState page)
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
            page.ReportOnce(onFailure, name);
        }
    }
}
