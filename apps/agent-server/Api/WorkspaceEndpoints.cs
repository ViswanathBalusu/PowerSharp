// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>The workspaces of a principal: list, create, rename, delete, the state and the deck as a file.</summary>
internal sealed class WorkspaceEndpoints(ApiServices services)
{
    private const string Pptx = "application/vnd.openxmlformats-officedocument.presentationml.presentation";

    private IWorkspaceCatalog Workspaces => services.Host.Workspaces;

    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        var endpoints = new WorkspaceEndpoints(services);
        _ = api.MapGet("/workspaces", (RequestDelegate)endpoints.ListAsync).WithRules(new EndpointRules());
        _ = api.MapPost("/workspaces", (RequestDelegate)endpoints.CreateAsync)
            .WithRules(new EndpointRules { Access = AccessGroups.Write, Body = RequestBody.File, Effect = DeckEffect.Deck });
        _ = api.MapGet("/workspaces/{id}", (RequestDelegate)endpoints.GetAsync).WithRules(new EndpointRules());
        _ = api.MapPatch("/workspaces/{id}", (RequestDelegate)endpoints.RenameAsync)
            .WithRules(new EndpointRules { Access = AccessGroups.Write, Body = RequestBody.Json, Effect = DeckEffect.Surroundings });
        _ = api.MapDelete("/workspaces/{id}", (RequestDelegate)endpoints.DeleteAsync).WithRules(new EndpointRules { Access = AccessGroups.Write, Effect = DeckEffect.Deck });
        _ = api.MapGet("/workspaces/{id}/state", (RequestDelegate)endpoints.GetStateAsync).WithRules(new EndpointRules());
        _ = api.MapGet("/workspaces/{id}/deck", (RequestDelegate)endpoints.DownloadAsync).WithRules(new EndpointRules { Access = AccessGroups.Read | AccessGroups.Export });
    }

    private async Task ListAsync(HttpContext context)
    {
        IReadOnlyList<WorkspaceInfo> workspaces = await Workspaces.ListAsync(ApiServices.PrincipalOf(context), context.RequestAborted);
        await ApiServices.WriteAsync(
            context, StatusCodes.Status200OK, new WorkspaceList([.. workspaces.Select(WorkspaceResource.Of)]), ApiJsonContext.Default.WorkspaceList);
    }

    // JSON asks for an empty deck or a template. Any other body is the deck itself.
    private async Task CreateAsync(HttpContext context)
    {
        Principal principal = ApiServices.PrincipalOf(context);

        // What is being made counts as well, so that requests at the same time cannot make more than one may have.
        using IDisposable place = services.Limiter.TryOpen(principal, OpenKind.NewWorkspace)!;
        IReadOnlyList<WorkspaceInfo> present = await Workspaces.ListAsync(principal, context.RequestAborted);
        if (present.Count + services.Limiter.CountOpen(principal, OpenKind.NewWorkspace) > services.Options.Limits.WorkspacesPerPrincipal)
        {
            await RequestLimits.RefuseAsync(context, null, "You have as many workspaces as the server allows. Delete one first.");
            return;
        }

        WorkspaceInfo created;
        if (ApiServices.IsJson(context.Request))
        {
            CreateWorkspaceRequest request = await services.ReadAsync(context, ApiJsonContext.Default.CreateWorkspaceRequest);
            created = request.TemplateId is { } template
                ? await Workspaces.CreateFromTemplateAsync(principal, template, request.Title, context.RequestAborted)
                : await Workspaces.CreateAsync(principal, request.Title, context.RequestAborted);
        }
        else
        {
            created = await Workspaces.CreateFromStreamAsync(principal, context.Request.Body, null, ApiServices.FileNameOf(context.Request), context.RequestAborted);
        }

        await ApiServices.CreatedAsync(context, "/api/v1/workspaces/" + created.Id, WorkspaceResource.Of(created), ApiJsonContext.Default.WorkspaceResource);
    }

    private async Task GetAsync(HttpContext context)
    {
        await WriteAsync(context, await Workspaces.GetAsync(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), context.RequestAborted));
    }

    private async Task RenameAsync(HttpContext context)
    {
        RenameWorkspaceRequest request = await services.ReadAsync(context, ApiJsonContext.Default.RenameWorkspaceRequest);
        await WriteAsync(context, await Workspaces.RenameAsync(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), request.Title, context.RequestAborted));
    }

    private async Task DeleteAsync(HttpContext context)
    {
        await Workspaces.DeleteAsync(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), context.RequestAborted);
        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    private async Task GetStateAsync(HttpContext context)
    {
        AgentUiState state = await services.Host.GetStateAsync(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), context.RequestAborted);
        await ApiServices.WriteJsonAsync(context, state.ToJson());
    }

    private async Task DownloadAsync(HttpContext context)
    {
        Principal principal = ApiServices.PrincipalOf(context);
        string id = ApiServices.WorkspaceOf(context);
        WorkspaceInfo info = await Workspaces.GetAsync(principal, id, context.RequestAborted);
        await ApiServices.SendFileAsync(context, await Workspaces.DownloadAsync(principal, id, context.RequestAborted), info.Title + ".pptx", Pptx);
    }

    private static Task WriteAsync(HttpContext context, WorkspaceInfo info)
    {
        return ApiServices.WriteAsync(context, StatusCodes.Status200OK, WorkspaceResource.Of(info), ApiJsonContext.Default.WorkspaceResource);
    }
}
