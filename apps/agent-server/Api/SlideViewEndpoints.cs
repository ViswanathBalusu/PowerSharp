// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.AgentServer.Api;

/// <summary>The content of a slide, the findings of the linter, and a slide next to how it looked before (FR-AGT-169, FR-AGT-170, FR-AGT-171).</summary>
internal sealed class SlideViewEndpoints(ApiServices services)
{
    private const int DefaultWidth = 960;
    private const int DefaultHeight = 540;
    private const int DefaultLimit = 50;

    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        var endpoints = new SlideViewEndpoints(services);
        _ = api.MapGet("/workspaces/{id}/slides/{slideId}/view", (RequestDelegate)endpoints.GetViewAsync).WithRules(new EndpointRules { Query = ["detail"] });
        _ = api.MapGet("/workspaces/{id}/slides/{slideId}/diff", (RequestDelegate)endpoints.CompareAsync)
            .WithRules(new EndpointRules { Query = ["fromVersion", "snapshot", "width", "height"] });
        _ = api.MapGet("/workspaces/{id}/lint", (RequestDelegate)endpoints.GetLintAsync).WithRules(new EndpointRules { Query = ["slide", "severity", "offset", "limit"] });
    }

    private async Task GetViewAsync(HttpContext context)
    {
        DetailLevel detail = ApiServices.QueryText(context, "detail") switch
        {
            "outline" => DetailLevel.Outline,
            null or "content" => DetailLevel.Content,
            "layout" => DetailLevel.Layout,
            "style" => DetailLevel.Style,
            "full" => DetailLevel.Full,
            _ => throw ApiServices.Rejected("The query 'detail' is 'outline', 'content', 'layout', 'style' or 'full'.", null),
        };
        string view = await services.Host.GetSlideViewAsync(
            ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), CanvasEndpoints.SlideOf(context), detail, context.RequestAborted);
        await ApiServices.WriteJsonAsync(context, view);
    }

    private async Task CompareAsync(HttpContext context)
    {
        long? version = ApiServices.QueryLong(context, "fromVersion");
        long? snapshot = ApiServices.QueryLong(context, "snapshot");
        SlideBaseline baseline = (version, snapshot) switch
        {
            ({ } value, null) => SlideBaseline.OfVersion(value),
            (null, { } value and <= int.MaxValue) => SlideBaseline.OfSnapshot((int)value),
            _ => throw ApiServices.Rejected("The query has either 'fromVersion' or 'snapshot'.", null),
        };
        var size = new SlideImageOptions(ApiServices.QueryNumber(context, "width", DefaultWidth), ApiServices.QueryNumber(context, "height", DefaultHeight), VisionImageFormat.Png);
        SlideComparison result = await services.Host.CompareSlideAsync(
            ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), CanvasEndpoints.SlideOf(context), baseline, size, context.RequestAborted);
        await ApiServices.WriteAsync(
            context,
            StatusCodes.Status200OK,
            new SlideDiffResource(
                result.Slide.ToString(),
                result.DeckVersion,
                result.IsSame,
                [.. result.Changed.Select(static item => item.ToString())],
                ImageResource.Of(result.Before),
                ImageResource.Of(result.After)),
            ApiJsonContext.Default.SlideDiffResource);
    }

    private async Task GetLintAsync(HttpContext context)
    {
        DiagnosticSeverity? severity = ApiServices.QueryText(context, "severity") switch
        {
            null => null,
            "error" => DiagnosticSeverity.Error,
            "warning" => DiagnosticSeverity.Warning,
            "info" => DiagnosticSeverity.Info,
            _ => throw ApiServices.Rejected("The query 'severity' is 'error', 'warning' or 'info'.", null),
        };
        LintPage page = await services.Host.GetLintAsync(
            ApiServices.PrincipalOf(context),
            ApiServices.WorkspaceOf(context),
            new LintQuery
            {
                Slide = ApiServices.QueryText(context, "slide") is { } slide ? CanvasEndpoints.SlideOf(slide) : null,
                Severity = severity,
                Offset = ApiServices.QueryNumber(context, "offset", 0),
                Limit = ApiServices.QueryNumber(context, "limit", DefaultLimit),
            },
            context.RequestAborted);
        await ApiServices.WriteAsync(
            context,
            StatusCodes.Status200OK,
            new LintResource(
                page.DeckVersion,
                page.Total,
                page.Counts,
                page.IsIncomplete,
                [.. page.Findings.Select(item => FindingResource.Of(item, services.Host.Options.Session.Operations))]),
            ApiJsonContext.Default.LintResource);
    }
}
