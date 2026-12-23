// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace PowerSharp.Mcp.Protocol;

/// <summary>
/// The metadata that every request of revision 2026-07-28 carries (FR-AIS-110). The SDK checks the version and the capabilities when a version is there; it
/// takes a request without one for a request of an older client, although no handshake happened. That case is refused here.
/// </summary>
internal static class RequestMetadata
{
    internal const string ProtocolVersion = "io.modelcontextprotocol/protocolVersion";

    /// <summary>Refuses a request that names no version on a connection without a legacy handshake.</summary>
    /// <exception cref="McpProtocolException">The version is missing (-32602).</exception>
    internal static void Require(JsonRpcRequest request)
    {
        if (request.Params is not JsonObject parameters
            || parameters["_meta"] is not JsonObject metadata
            || metadata[ProtocolVersion] is not JsonValue version
            || version.GetValueKind() != JsonValueKind.String)
        {
            throw new McpProtocolException("Every request must include '_meta/" + ProtocolVersion + "'. This server implements " + Discovery.CurrentVersion + ".", McpErrorCode.InvalidParams);
        }
    }

    /// <summary>
    /// Refuses a request whose parameters are missing or have the wrong JSON type. The SDK would read them into its types and call the mistake an
    /// internal error of the server.
    /// </summary>
    /// <exception cref="McpProtocolException">A parameter is wrong (-32602).</exception>
    internal static void RequireParameters(JsonRpcRequest request)
    {
        switch (request.Method)
        {
            case RequestMethods.ToolsCall or RequestMethods.PromptsGet:
                Require(request, "name", JsonValueKind.String);
                Require(request, "arguments", JsonValueKind.Object, isOptional: true);
                break;
            case RequestMethods.ResourcesRead or RequestMethods.ResourcesSubscribe or RequestMethods.ResourcesUnsubscribe:
                Require(request, "uri", JsonValueKind.String);
                break;
            case RequestMethods.SubscriptionsListen:
                Require(request, "notifications", JsonValueKind.Object);
                break;
            case RequestMethods.ToolsList or RequestMethods.PromptsList or RequestMethods.ResourcesList or RequestMethods.ResourcesTemplatesList:
                Require(request, "cursor", JsonValueKind.String, isOptional: true);
                break;
        }
    }

    private static void Require(JsonRpcRequest request, string name, JsonValueKind kind, bool isOptional = false)
    {
        JsonNode? value = (request.Params as JsonObject)?[name];
        if (value is null ? !isOptional : value.GetValueKind() != kind)
        {
            throw new McpProtocolException(
                "The parameter '" + name + "' of " + request.Method + (value is null ? " is missing." : " has the wrong type; it must be " + (kind == JsonValueKind.String ? "a string." : "an object.")),
                McpErrorCode.InvalidParams);
        }
    }
}
