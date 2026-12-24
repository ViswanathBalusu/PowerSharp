// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>Gives an open question of a run in full, with the pictures of an approval. The answer goes to <c>/agui</c>, where the run goes on.</summary>
internal static class InteractionEndpoints
{
    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        _ = api.MapGet(
            "/workspaces/{id}/interactions/{interactionId}",
            (RequestDelegate)(async context =>
            {
                Interaction interaction = await services.Host.GetInteractionAsync(
                    ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), ApiServices.RouteText(context, "interactionId"), context.RequestAborted);
                await ApiServices.WriteJsonAsync(context, interaction.ToJson());
            })).WithRules(new EndpointRules());
        _ = api.MapGet(
            "/workspaces/{id}/interactions/{interactionId}/previews/{number}",
            (RequestDelegate)(async context =>
            {
                if (!int.TryParse(ApiServices.RouteText(context, "number"), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
                {
                    throw ApiServices.Rejected("A preview has a number.", null);
                }

                SlideImage image = await services.Host.Canvas.GetApprovalPreviewAsync(
                    ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), ApiServices.RouteText(context, "interactionId"), number, context.RequestAborted);
                await CanvasEndpoints.WriteImageAsync(context, image, ApiServices.NoStore);
            })).WithRules(new EndpointRules());
    }
}
