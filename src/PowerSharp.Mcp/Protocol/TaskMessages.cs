// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Protocol;

/// <summary>The messages of the Tasks extension (SEP-2663). Without its own package of the SDK, for the reasons of ADR-0012.</summary>
internal static class TaskMessages
{
    internal const string Extension = "io.modelcontextprotocol/tasks";
    internal const string Get = "tasks/get";
    internal const string Update = "tasks/update";
    internal const string Cancel = "tasks/cancel";
    internal const string TaskId = "taskId";

    /// <summary>Makes the answer to a call that became a task.</summary>
    internal static CreatedTaskResult ToCreated(McpTask task)
    {
        return new CreatedTaskResult
        {
            ResultType = "task",
            TaskId = task.Id,
            Status = NameOf(task.Status),
            CreatedAt = task.CreatedAt,
            LastUpdatedAt = task.UpdatedAt,
            TimeToLive = (long)task.TimeToLive.TotalMilliseconds,
            PollInterval = (long)task.PollInterval.TotalMilliseconds,
        };
    }

    /// <summary>Makes the answer to <c>tasks/get</c>.</summary>
    /// <param name="task">The task.</param>
    /// <param name="convert">Makes the result of the call from that of the application.</param>
    internal static JsonObject ToState(McpTask task, Func<McpToolResult, CallToolResult> convert)
    {
        CreatedTaskResult state = ToCreated(task);
        state.ResultType = "complete";
        JsonObject json = JsonSerializer.SerializeToNode(state, TaskJsonContext.Default.CreatedTaskResult)!.AsObject();
        if (task.Result is { } result)
        {
            JsonNode content = JsonSerializer.SerializeToNode(convert(result), McpJsonUtilities.DefaultOptions.GetTypeInfo(typeof(CallToolResult)))!;
            content["resultType"] = "complete";
            json["result"] = content;
        }

        if (task.Status == McpTaskStatus.Failed)
        {
            string message = task.Failure?.Message ?? "The tool failed unexpectedly.";
            json["statusMessage"] = message;
            json["error"] = new JsonObject { ["code"] = (int)(task.Failure is null ? McpErrorCode.InternalError : McpErrorCode.InvalidParams), ["message"] = message };
        }

        return json;
    }

    private static string NameOf(McpTaskStatus status)
    {
        return status switch
        {
            McpTaskStatus.Working => "working",
            McpTaskStatus.Completed => "completed",
            McpTaskStatus.Failed => "failed",
            _ => "cancelled",
        };
    }
}

/// <summary>The state of a task on the wire.</summary>
internal sealed class CreatedTaskResult : Result
{
    [JsonPropertyName("taskId")]
    public string TaskId { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; set; }

    [JsonPropertyName("lastUpdatedAt")]
    public DateTimeOffset LastUpdatedAt { get; set; }

    [JsonPropertyName("ttlMs")]
    public long TimeToLive { get; set; }

    [JsonPropertyName("pollIntervalMs")]
    public long PollInterval { get; set; }
}

[JsonSerializable(typeof(CreatedTaskResult))]
internal sealed partial class TaskJsonContext : JsonSerializerContext;
