// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Server;

/// <summary>Turns what tools answer into results of the protocol (FR-AIS-118).</summary>
internal static class ErrorMapping
{
    private const int MaxUriLength = 2048;

    /// <summary>
    /// Maps the outcome of a tool. A failure is a result with <c>isError</c> and the error JSON of spec 38 section 6.4 as text. It has no structured content
    /// unless it has the form of the output schema, which clients check it against.
    /// </summary>
    internal static McpToolResult ToResult(ToolOutcome outcome)
    {
        return new McpToolResult(outcome.Json)
        {
            IsError = outcome.IsError,
            Structured = outcome.IsStructured ? JsonElement.Parse(outcome.Json, new JsonDocumentOptions { MaxDepth = 1024 }) : null,
        };
    }

    /// <summary>Maps an exception of a tool that the host added. The model gets an ID and not the text, which may tell about the machine.</summary>
    internal static McpToolResult ToResult(Exception exception, Action<Exception, string>? unexpectedError)
    {
        string id = RandomNumberGenerator.GetHexString(32, lowercase: true);
        unexpectedError?.Invoke(exception, id);
        return ToResult(ToolOutcome.Failure(new ToolError("PSA3809", "The tool failed unexpectedly.")
        {
            Hint = "Try another way, or report the correlation ID to the operator.",
            CorrelationId = id,
        }));
    }

    internal static McpFailureException UnknownTool(string name)
    {
        return new McpFailureException(McpFailureKind.InvalidParameters, "Unknown tool: " + Shown(name));
    }

    internal static McpFailureException UnknownPrompt(string name)
    {
        return new McpFailureException(McpFailureKind.InvalidParameters, "Unknown prompt: " + Shown(name));
    }

    /// <summary>Makes the error for a resource. Its data repeats the URI of the request, which the client knows, without a very long rest.</summary>
    internal static McpFailureException UnknownResource(string uri)
    {
        return new McpFailureException(McpFailureKind.ResourceNotFound, "Resource not found", uri.Length > MaxUriLength ? uri[..MaxUriLength] : uri);
    }

    internal static string Shown(string text)
    {
        return PowerSharp.Primitives.Diagnostics.MessageText.Sanitize(text);
    }
}
