// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>
/// Takes the files that a person gives the agent. The body is the file; the host reads it as a stream, finds out by itself what it is and takes only what it knows (FR-AGT-164).
/// No endpoint gives an upload back, so a file with scripts never comes from the application's origin (FR-AGT-357).
/// </summary>
internal static class FileEndpoints
{
    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        _ = api.MapPost(
            "/workspaces/{id}/files",
            (RequestDelegate)(async context =>
            {
                UploadRecord record = await services.Host.Artifacts.UploadAsync(
                    ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), context.Request.Body, ApiServices.FileNameOf(context.Request), context.RequestAborted);
                await ApiServices.WriteAsync(context, StatusCodes.Status201Created, UploadResource.Of(record), ApiJsonContext.Default.UploadResource);
            })).WithRules(new EndpointRules { Access = AccessGroups.Write, Body = RequestBody.File, Effect = DeckEffect.Surroundings });
    }
}
