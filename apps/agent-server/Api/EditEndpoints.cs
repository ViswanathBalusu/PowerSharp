// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>The edits of a person: operations, undo, redo and checkpoints. Each names the version of the deck that it was made for, and each ends in a call of the host.</summary>
internal sealed class EditEndpoints(ApiServices services)
{
    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        var endpoints = new EditEndpoints(services);
        var rules = new EndpointRules { Access = AccessGroups.Write, Body = RequestBody.Json, Effect = DeckEffect.Deck };
        _ = api.MapPost("/workspaces/{id}/operations", (RequestDelegate)endpoints.ApplyAsync).WithRules(rules);
        _ = api.MapPost("/workspaces/{id}/undo", (RequestDelegate)endpoints.UndoAsync).WithRules(rules);
        _ = api.MapPost("/workspaces/{id}/redo", (RequestDelegate)endpoints.RedoAsync).WithRules(rules);
        _ = api.MapPost("/workspaces/{id}/checkpoints", (RequestDelegate)endpoints.CreateCheckpointAsync).WithRules(rules with { Effect = DeckEffect.Surroundings });
    }

    private async Task ApplyAsync(HttpContext context)
    {
        Principal principal = ApiServices.PrincipalOf(context);
        string workspace = ApiServices.WorkspaceOf(context);
        ReadOnlyMemory<byte> envelope = JsonMarshal.GetRawUtf8Value(await services.ReadJsonAsync(context)).ToArray();
        OperationRegistry registry = services.Host.Options.Session.Operations;
        RequestReadResult read = RequestReader.Read(envelope, registry, services.Host.Options.Tools.RequestLimits);
        if (!read.Succeeded)
        {
            // A stranger must not learn from the answer whether there is such a workspace.
            _ = await services.Host.Workspaces.GetAsync(principal, workspace, context.RequestAborted);
            await ProblemDocuments.WriteRejectionAsync(context, read.Errors[0].Code, ErrorsOf(read), null);
            return;
        }

        UserEditResult result = await services.Host.ApplyUserEditAsync(new UserEdit(principal, workspace, read.Request, ChangeChannel.Web), context.RequestAborted);
        string json = result.Apply!.ToJson(registry);
        if (result.ErrorCode is { } code)
        {
            using var document = JsonDocument.Parse(json);
            await ProblemDocuments.WriteRejectionAsync(context, code, document.RootElement.TryGetProperty("errors", out JsonElement errors) ? errors : null, result.VersionBefore);
            return;
        }

        await ApiServices.WriteJsonAsync(context, json);
    }

    private async Task UndoAsync(HttpContext context)
    {
        HistoryRequest request = await services.ReadAsync(context, ApiJsonContext.Default.HistoryRequest);
        if (request is { Checkpoint: not null, Steps: not null })
        {
            throw ApiServices.Rejected("Give a number of steps or a checkpoint, and not both.", "/checkpoint");
        }

        UserHistoryEdit edit = EditOf(context, request.IfMatchVersion);
        await AnswerAsync(context, request.Checkpoint is { } name
            ? await services.Host.UndoToCheckpointAsync(edit, name, context.RequestAborted)
            : await services.Host.UndoAsync(edit, request.Steps ?? 1, context.RequestAborted));
    }

    private async Task RedoAsync(HttpContext context)
    {
        HistoryRequest request = await services.ReadAsync(context, ApiJsonContext.Default.HistoryRequest);
        if (request.Checkpoint is not null)
        {
            throw ApiServices.Rejected("Redo takes a number of steps.", "/checkpoint");
        }

        await AnswerAsync(context, await services.Host.RedoAsync(EditOf(context, request.IfMatchVersion), request.Steps ?? 1, context.RequestAborted));
    }

    private async Task CreateCheckpointAsync(HttpContext context)
    {
        CheckpointRequest request = await services.ReadAsync(context, ApiJsonContext.Default.CheckpointRequest);
        WorkspaceCheckpoint? checkpoint = await services.Host.CreateCheckpointAsync(EditOf(context, request.IfMatchVersion), request.Name, context.RequestAborted);
        await (checkpoint is null
            ? ProblemDocuments.WriteRejectionAsync(context, ProblemDocuments.StaleRead, null, null)
            : ApiServices.WriteAsync(
                context, StatusCodes.Status201Created, new CheckpointResource(checkpoint.Name, checkpoint.Version), ApiJsonContext.Default.CheckpointResource));
    }

    internal static UserHistoryEdit EditOf(HttpContext context, long? version)
    {
        return new UserHistoryEdit(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), version, ChangeChannel.Web);
    }

    private static Task AnswerAsync(HttpContext context, UserEditResult result)
    {
        return result.ErrorCode is { } code
            ? ProblemDocuments.WriteRejectionAsync(context, code, null, result.VersionBefore)
            : ApiServices.WriteAsync(
                context, StatusCodes.Status200OK, new HistoryResult(result.VersionBefore, result.VersionAfter, result.Steps), ApiJsonContext.Default.HistoryResult);
    }

    // The same members as an error of a result has (spec 38 section 6.3).
    private static JsonElement ErrorsOf(RequestReadResult read)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (RequestError error in read.Errors)
            {
                writer.WriteStartObject();
                writer.WriteString("code", error.Code);
                writer.WriteString("message", error.Message);
                writer.WriteString("jsonPointer", error.JsonPointer);
                if (error.OperationIndex is { } index)
                {
                    writer.WriteNumber("opIndex", index);
                }

                if (error.Hint is { } hint)
                {
                    writer.WriteString("hint", hint);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return JsonElement.Parse(buffer.ToArray());
    }
}
