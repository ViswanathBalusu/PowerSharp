// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using PowerSharp.Mcp.Protocol;

namespace PowerSharp.Mcp.Transports;

/// <summary>A refusal of a request before the protocol library sees it.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Code">The JSON-RPC error code.</param>
/// <param name="Message">The message, which repeats nothing of the request but names.</param>
internal sealed record HttpRefusal(int Status, int Code, string Message);

/// <summary>What the checks found out about a request.</summary>
/// <param name="Version">The revision of the protocol, or <see langword="null"/> for the handshake of an old client.</param>
/// <param name="IsLegacy">Whether the request is one of revision 2025-11-25 or earlier.</param>
internal readonly record struct HttpRequestKind(string? Version, bool IsLegacy);

/// <summary>
/// Compares the headers of a request with its body (FR-AIS-129). A gateway decides by the headers and the server by the body, so a difference between them
/// would let a request through that the gateway thinks is another one.
/// </summary>
internal static class HttpHeaderChecks
{
    internal const string ProtocolVersion = "MCP-Protocol-Version";
    internal const string Method = "Mcp-Method";
    internal const string Name = "Mcp-Name";

    internal const int HeaderMismatch = -32020;
    internal const int MissingCapability = -32021;
    internal const int UnsupportedVersion = -32022;
    internal const int InvalidRequest = -32600;
    internal const int MethodNotFound = -32601;
    internal const int InvalidParameters = -32602;

    // What a client of revision 2025-03-26 speaks, which does not send the version.
    private const string OldestHttpVersion = "2025-03-26";

    /// <summary>Checks a request or a notification.</summary>
    internal static HttpRefusal? Check(IHeaderDictionary headers, string method, JsonElement message, bool acceptsLegacy, out HttpRequestKind kind)
    {
        kind = default;
        _ = message.TryGetProperty("params", out JsonElement parameters);
        string? inBody = VersionOf(parameters);
        if (!TryGetSingle(headers, ProtocolVersion, out string? inHeader))
        {
            return Mismatch(ProtocolVersion + " is there more than once.");
        }

        bool isOld = inBody is null && (inHeader is null || string.CompareOrdinal(inHeader, Discovery.CurrentVersion) < 0);
        if (isOld)
        {
            if (acceptsLegacy)
            {
                // Such a client need not send the other headers. When they are there, a gateway may have decided by them.
                kind = new HttpRequestKind(method == "initialize" ? null : inHeader ?? OldestHttpVersion, IsLegacy: true);
                return CheckMethod(headers, method, isRequired: false) ?? CheckName(headers, method, parameters, isRequired: false);
            }

            return method == "initialize"
                ? new HttpRefusal(StatusCodes.Status400BadRequest, UnsupportedVersion, "This server implements revision " + Discovery.CurrentVersion + " and does not accept the initialize handshake.")
                : Mismatch(ProtocolVersion + " is missing or names a revision that this server does not accept.");
        }

        if (inHeader is null)
        {
            return Mismatch(ProtocolVersion + " is missing.");
        }

        if (inBody is null)
        {
            return message.TryGetProperty("id", out _)
                ? new HttpRefusal(StatusCodes.Status400BadRequest, InvalidParameters, "Every request must include '_meta/" + RequestMetadata.ProtocolVersion + "'.")
                : CheckMethod(headers, method);
        }

        if (inHeader != inBody)
        {
            return Mismatch(ProtocolVersion + " differs from the version in the body.");
        }

        kind = new HttpRequestKind(inBody, IsLegacy: false);
        return CheckMethod(headers, method) ?? CheckName(headers, method, parameters);
    }

    /// <summary>Gets the member of the parameters that <c>Mcp-Name</c> repeats, or <see langword="null"/> for a method without one.</summary>
    internal static string? NameParameterOf(string method)
    {
        return method switch
        {
            "tools/call" or "prompts/get" => "name",
            "resources/read" => "uri",
            "tasks/get" or "tasks/update" or "tasks/cancel" => "taskId",
            _ => null,
        };
    }

    private static string? VersionOf(JsonElement parameters)
    {
        return parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("_meta", out JsonElement meta) && meta.ValueKind == JsonValueKind.Object
            && meta.TryGetProperty(RequestMetadata.ProtocolVersion, out JsonElement version) && version.ValueKind == JsonValueKind.String
            ? version.GetString()
            : null;
    }

    private static HttpRefusal? CheckMethod(IHeaderDictionary headers, string method, bool isRequired = true)
    {
        return !TryGetSingle(headers, Method, out string? value) || (value is null && isRequired) ? Mismatch(Method + " is missing or there more than once.")
            : value is not null && value != method ? Mismatch(Method + " differs from the method in the body.")
            : null;
    }

    private static HttpRefusal? CheckName(IHeaderDictionary headers, string method, JsonElement parameters, bool isRequired = true)
    {
        string? parameter = NameParameterOf(method);
        if (!TryGetSingle(headers, Name, out string? value) || (value is null && isRequired && parameter is not null))
        {
            return Mismatch(Name + " is missing or there more than once.");
        }

        if (value is null)
        {
            return null;
        }

        if (parameter is null)
        {
            return Mismatch(Name + " is there, but the method names nothing.");
        }

        // A name that is not there or no string is the next check's business; the header cannot agree with it.
        return parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty(parameter, out JsonElement name) && name.ValueKind == JsonValueKind.String && HeaderText.Decode(value) == name.GetString()
            ? null
            : Mismatch(Name + " differs from '" + parameter + "' in the body.");
    }

    private static bool TryGetSingle(IHeaderDictionary headers, string name, out string? value)
    {
        StringValues values = headers[name];
        value = values.Count == 1 ? values[0] : null;
        return values.Count <= 1;
    }

    private static HttpRefusal Mismatch(string message)
    {
        return new HttpRefusal(StatusCodes.Status400BadRequest, HeaderMismatch, "Header mismatch: " + message);
    }
}
