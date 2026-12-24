// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>What was changed in a workspace, by whom and when (FR-AGT-171).</summary>
internal sealed class ChangeEndpoints(ApiServices services)
{
    private const int DefaultLimit = 50;

    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        var endpoints = new ChangeEndpoints(services);
        _ = api.MapGet("/workspaces/{id}/changes", (RequestDelegate)endpoints.ListAsync).WithRules(new EndpointRules { Query = ["offset", "limit"] });
    }

    private async Task ListAsync(HttpContext context)
    {
        ChangePage page = await services.Host.GetChangesAsync(
            ApiServices.PrincipalOf(context),
            ApiServices.WorkspaceOf(context),
            ApiServices.QueryNumber(context, "offset", 0),
            ApiServices.QueryNumber(context, "limit", DefaultLimit),
            context.RequestAborted);
        await ApiServices.WriteAsync(
            context,
            StatusCodes.Status200OK,
            new ChangeListResource(page.DeckVersion, page.Total, [.. page.Changes.Select(ChangeResource.Of)]),
            ApiJsonContext.Default.ChangeListResource);
    }
}
