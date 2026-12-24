// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>The snapshots of a workspace, and the way back to one (FR-AGT-030).</summary>
internal sealed class SnapshotEndpoints(ApiServices services)
{
    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        var endpoints = new SnapshotEndpoints(services);
        _ = api.MapGet("/workspaces/{id}/snapshots", (RequestDelegate)endpoints.ListAsync).WithRules(new EndpointRules());
        _ = api.MapPost("/workspaces/{id}/snapshots/{snapshot}/restore", (RequestDelegate)endpoints.RestoreAsync)
            .WithRules(new EndpointRules { Access = AccessGroups.Write, Body = RequestBody.Json, Effect = DeckEffect.Deck });
    }

    private async Task ListAsync(HttpContext context)
    {
        IReadOnlyList<WorkspaceSnapshot> snapshots = await services.Host.GetSnapshotsAsync(
            ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), context.RequestAborted);
        await ApiServices.WriteAsync(
            context, StatusCodes.Status200OK, new SnapshotList([.. snapshots.Select(SnapshotResource.Of)]), ApiJsonContext.Default.SnapshotList);
    }

    private async Task RestoreAsync(HttpContext context)
    {
        if (!int.TryParse(ApiServices.RouteText(context, "snapshot"), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
        {
            throw ApiServices.Rejected("The number of a snapshot is a number.", null);
        }

        RestoreRequest request = await services.ReadAsync(context, ApiJsonContext.Default.RestoreRequest);
        UserEditResult result = await services.Host.RestoreSnapshotAsync(EditEndpoints.EditOf(context, request.IfMatchVersion), number, context.RequestAborted);
        await (result.ErrorCode is { } code
            ? ProblemDocuments.WriteRejectionAsync(context, code, null, result.VersionBefore)
            : ApiServices.WriteAsync(
                context, StatusCodes.Status200OK, new HistoryResult(result.VersionBefore, result.VersionAfter, 1), ApiJsonContext.Default.HistoryResult));
    }
}
