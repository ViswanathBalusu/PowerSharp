// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>Cancels a run. Runs start behind <c>/agui</c> only.</summary>
internal static class RunEndpoints
{
    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        _ = api.MapPost(
            "/runs/{runId}/cancel",
            (RequestDelegate)(async context =>
            {
                await services.Host.CancelRunAsync(ApiServices.PrincipalOf(context), ApiServices.RouteText(context, "runId"), context.RequestAborted);
                context.Response.StatusCode = StatusCodes.Status204NoContent;
            })).WithRules(new EndpointRules { Access = AccessGroups.Write, Effect = DeckEffect.Surroundings });
    }
}
