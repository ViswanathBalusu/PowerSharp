// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Protocol;
using PowerSharp.Mcp.Transports;

namespace PowerSharp.Mcp.Auth;

/// <summary>What a tool does, for the scopes of FR-AIS-125.</summary>
internal enum ToolGroup
{
    Read,
    Write,
    Export,
}

/// <summary>Who asks, and whether the token allows what is asked (FR-AIS-123, FR-AIS-125).</summary>
internal sealed class ScopePolicy(McpAuthorizationOptions options, McpApplication application)
{
    private const string Scheme = "Bearer ";

    // No token of a sane issuer is longer, and a validator should not have to parse megabytes for a stranger.
    private const int MaxTokenLength = 16 * 1024;

    /// <summary>Finds the principal of a request, or the status to refuse it with.</summary>
    internal async ValueTask<(McpPrincipal? Principal, int Status)> AuthenticateAsync(StringValues authorization, CancellationToken cancellationToken)
    {
        if (authorization.Count != 1 || authorization[0] is not { } value || !value.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return (null, StatusCodes.Status401Unauthorized);
        }

        string token = value[Scheme.Length..].Trim();
        if (token.Length is 0 or > MaxTokenLength)
        {
            return (null, StatusCodes.Status401Unauthorized);
        }

        try
        {
            McpPrincipal? principal = await options.Validator.ValidateAsync(token, cancellationToken).ConfigureAwait(false);
            return string.IsNullOrEmpty(principal?.Id) ? (null, StatusCodes.Status401Unauthorized) : (principal, StatusCodes.Status200OK);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The keys cannot be had, for example. That is no statement about the token, and no reason to let anybody in.
            application.ReportUnexpected(exception);
            return (null, StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>Makes the value of <c>WWW-Authenticate</c> (RFC 6750 section 3, RFC 9728 section 5.1).</summary>
    internal string Challenge(string? error, string? scope = null)
    {
        string metadata = "resource_metadata=\"" + ProtectedResourceMetadata.AddressOf(options.Resource) + "\"";
        scope ??= error is null ? options.ReadScope : null;
        return Scheme + (error is null ? string.Empty : "error=\"" + error + "\", ") + (scope is null ? string.Empty : "scope=\"" + scope + "\", ") + metadata;
    }

    /// <summary>Gets the scope that the request needs and the token does not have, or <see langword="null"/>.</summary>
    internal string? MissingScope(McpPrincipal principal, string method, JsonElement message)
    {
        ToolGroup group;
        switch (method)
        {
            case "server/discover" or "initialize" or "ping":
                return null;
            case "tools/call":
                group = StreamableHttpTransport.ToolOf(message) is { } tool ? application.GroupOf(tool) : ToolGroup.Write;
                break;
            case TaskMessages.Cancel:
                // Stopping a tool is as much as starting it. A task that is not there needs only what asking for it needs.
                group = message.TryGetProperty("params", out JsonElement parameters) && parameters.ValueKind == JsonValueKind.Object
                    && parameters.TryGetProperty(TaskMessages.TaskId, out JsonElement id) && id.ValueKind == JsonValueKind.String
                    ? application.GroupOfTask(principal.Id, id.GetString()!) ?? ToolGroup.Read
                    : ToolGroup.Read;
                break;
            default:
                group = ToolGroup.Read;
                break;
        }

        string? needed = group switch
        {
            ToolGroup.Read => options.ReadScope,
            ToolGroup.Export => options.ExportScope,
            _ => options.WriteScope,
        };
        return needed is null || principal.Scopes.Contains(needed, StringComparer.Ordinal) ? null : needed;
    }
}
