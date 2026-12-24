// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>Exports a deck and gives the files, as downloads only (FR-AGT-357).</summary>
internal sealed class ArtifactEndpoints(ApiServices services)
{
    private IArtifactCatalog Artifacts => services.Host.Artifacts;

    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        var endpoints = new ArtifactEndpoints(services);
        _ = api.MapPost("/workspaces/{id}/exports", (RequestDelegate)endpoints.ExportAsync)
            .WithRules(new EndpointRules { Access = AccessGroups.Read | AccessGroups.Export, Body = RequestBody.Json, Effect = DeckEffect.Surroundings });
        _ = api.MapGet("/workspaces/{id}/artifacts", (RequestDelegate)endpoints.ListAsync).WithRules(new EndpointRules());
        _ = api.MapGet("/workspaces/{id}/artifacts/{artifactId}", (RequestDelegate)endpoints.DownloadAsync)
            .WithRules(new EndpointRules { Access = AccessGroups.Read | AccessGroups.Export });
    }

    private async Task ExportAsync(HttpContext context)
    {
        string workspace = ApiServices.WorkspaceOf(context);
        ArtifactExportResult result = await Artifacts.ExportAsync(ApiServices.PrincipalOf(context), workspace, await services.ReadJsonAsync(context), context.RequestAborted);
        if (result.Artifact is not { } artifact)
        {
            JsonElement? errors = result.Result.TryGetProperty("error", out JsonElement error) ? JsonElement.Parse("[" + error.GetRawText() + "]") : null;
            await ProblemDocuments.WriteRejectionAsync(context, result.ErrorCode ?? ProblemDocuments.InternalError, errors, null);
            return;
        }

        await ApiServices.CreatedAsync(
            context,
            "/api/v1/workspaces/" + workspace + "/artifacts/" + artifact.Id,
            new ExportResource(ArtifactResource.Of(artifact), result.Result),
            ApiJsonContext.Default.ExportResource);
    }

    private async Task ListAsync(HttpContext context)
    {
        IReadOnlyList<ArtifactRecord> list = await Artifacts.ListArtifactsAsync(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), context.RequestAborted);
        await ApiServices.WriteAsync(context, StatusCodes.Status200OK, new ArtifactList([.. list.Select(ArtifactResource.Of)]), ApiJsonContext.Default.ArtifactList);
    }

    private async Task DownloadAsync(HttpContext context)
    {
        Principal principal = ApiServices.PrincipalOf(context);
        string workspace = ApiServices.WorkspaceOf(context);
        ArtifactRecord record = await Artifacts.GetArtifactAsync(principal, workspace, ApiServices.RouteText(context, "artifactId"), context.RequestAborted);
        await ApiServices.SendFileAsync(context, await Artifacts.OpenArtifactAsync(principal, workspace, record.Id, context.RequestAborted), record.Name, record.MediaType);
    }
}
