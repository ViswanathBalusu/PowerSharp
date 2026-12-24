// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.AgentInterface;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.AgentServer.Api;

/// <summary>Pictures of slides and the map of what is where on them. Pictures are raster images only (FR-AGT-511).</summary>
internal sealed class CanvasEndpoints(ICanvasService canvas)
{
    private const int DefaultWidth = 1280;
    private const int DefaultHeight = 720;

    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        var endpoints = new CanvasEndpoints(services.Host.Canvas);
        _ = api.MapGet("/workspaces/{id}/slides/{slideId}/image", (RequestDelegate)endpoints.GetImageAsync)
            .WithRules(new EndpointRules { Query = ["width", "height", "format", "rev", "deck"] });
        _ = api.MapGet("/workspaces/{id}/slides/{slideId}/hitmap", (RequestDelegate)endpoints.GetHitMapAsync)
            .WithRules(new EndpointRules { Query = ["width", "height", "scope"] });
    }

    /// <summary>Sends a picture.</summary>
    /// <param name="context">The request.</param>
    /// <param name="image">The picture.</param>
    /// <param name="caching">The value of <c>Cache-Control</c>.</param>
    internal static async Task WriteImageAsync(HttpContext context, SlideImage image, string caching)
    {
        HttpResponse response = context.Response;
        response.ContentType = image.MediaType;
        response.ContentLength = image.Data.Length;
        response.Headers.CacheControl = caching;

        // Two people can use one browser, one after the other.
        response.Headers.Vary = "Authorization";
        response.Headers["X-Slide-Rev"] = image.Rev.ToString(CultureInfo.InvariantCulture);
        await response.Body.WriteAsync(image.Data, context.RequestAborted);
    }

    private async Task GetImageAsync(HttpContext context)
    {
        SlideImageOptions size = SizeOf(context, FormatOf(ApiServices.QueryText(context, "format")));
        long? rev = ApiServices.QueryLong(context, "rev");
        string? deck = ApiServices.QueryText(context, "deck");
        SlideImage image = await canvas.GetSlideImageAsync(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), SlideOf(context), size, context.RequestAborted);

        // The revs of a slide begin again when the deck is loaded again, so a rev alone can stand for two pictures, and the address must name the loaded deck as well.
        bool isExact = rev == image.Rev && image.DeckEtag is { } tag && deck == IdentityOf(tag);
        await WriteImageAsync(context, image, isExact ? "private, max-age=31536000, immutable" : "private, no-cache");
    }

    private async Task GetHitMapAsync(HttpContext context)
    {
        MarkScope scope = ApiServices.QueryText(context, "scope") switch
        {
            null or "topLevel" => MarkScope.TopLevelShapes,
            "all" => MarkScope.AllShapes,
            _ => throw ApiServices.Rejected("The query 'scope' is 'topLevel' or 'all'.", null),
        };
        HitMap map = await canvas.GetHitMapAsync(
            ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), SlideOf(context), SizeOf(context, VisionImageFormat.Png), scope, context.RequestAborted);
        await ApiServices.WriteJsonAsync(context, map.ToJson());
    }

    /// <summary>Gets the part of the tag of a deck that is another one each time the deck is loaded.</summary>
    internal static string IdentityOf(string etag)
    {
        int hyphen = etag.LastIndexOf('-');
        return hyphen < 0 ? etag : etag[..hyphen];
    }

    internal static ElementRef SlideOf(HttpContext context)
    {
        return SlideOf(ApiServices.RouteText(context, "slideId"));
    }

    /// <summary>Makes the ref of a slide from its ID in an address or a query.</summary>
    internal static ElementRef SlideOf(string text)
    {
        return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint id)
            ? new ElementRef(RefScope.Slide(id))
            : throw ApiServices.Rejected("The ID of a slide is a number.", null);
    }

    private static SlideImageOptions SizeOf(HttpContext context, VisionImageFormat format)
    {
        return new SlideImageOptions(ApiServices.QueryNumber(context, "width", DefaultWidth), ApiServices.QueryNumber(context, "height", DefaultHeight), format);
    }

    private static VisionImageFormat FormatOf(string? text)
    {
        return text switch
        {
            null or "png" => VisionImageFormat.Png,
            "jpeg" => VisionImageFormat.Jpeg,
            _ => throw ApiServices.Rejected("The query 'format' is 'png' or 'jpeg'.", null),
        };
    }
}
