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
internal sealed class ScopePolicy
{
    private const string Scheme = "Bearer ";

    // No token of a sane issuer is longer, and a validator should not have to parse megabytes for a stranger.
    private const int MaxTokenLength = 16 * 1024;

    private readonly McpApplication _application;
    private readonly IMcpTokenValidator? _validator;
    private readonly Func<HttpContext, McpPrincipal?>? _principalOf;
    private readonly string? _read;
    private readonly string? _write;
    private readonly string? _export;
    private readonly string? _metadata;

    /// <summary>Initializes the policy of an endpoint that checks the tokens.</summary>
    internal ScopePolicy(McpAuthorizationOptions options, McpApplication application)
    {
        _application = application;
        _validator = options.Validator;
        (_read, _write, _export) = (options.ReadScope, options.WriteScope, options.ExportScope);
        _metadata = ProtectedResourceMetadata.AddressOf(options.Resource);
    }

    /// <summary>Initializes the policy of an endpoint in an application that has checked them.</summary>
    internal ScopePolicy(McpHostAuthentication options, McpApplication application)
    {
        _application = application;
        _principalOf = options.PrincipalOf;
        (_read, _write, _export) = (options.ReadScope, options.WriteScope, options.ExportScope);
        _metadata = options.ResourceMetadata?.AbsoluteUri;
    }

    /// <summary>Makes the policy of the options, or none when everybody is the same.</summary>
    internal static ScopePolicy? Of(McpHttpOptions options, McpApplication application)
    {
        return options.HostAuthentication is { } host ? new ScopePolicy(host, application) : options.Authorization is { } own ? new ScopePolicy(own, application) : null;
    }

    /// <summary>Finds the principal of a request, or the status to refuse it with.</summary>
    internal async ValueTask<(McpPrincipal? Principal, int Status)> AuthenticateAsync(HttpContext context)
    {
        if (_validator is null)
        {
            McpPrincipal? known = _principalOf!(context);
            return string.IsNullOrEmpty(known?.Id) ? (null, StatusCodes.Status401Unauthorized) : (known, StatusCodes.Status200OK);
        }

        StringValues authorization = context.Request.Headers.Authorization;
        CancellationToken cancellationToken = context.RequestAborted;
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
            McpPrincipal? principal = await _validator.ValidateAsync(token, cancellationToken).ConfigureAwait(false);
            return string.IsNullOrEmpty(principal?.Id) ? (null, StatusCodes.Status401Unauthorized) : (principal, StatusCodes.Status200OK);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The keys cannot be had, for example. That is no statement about the token, and no reason to let anybody in.
            _application.ReportUnexpected(exception);
            return (null, StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>Makes the value of <c>WWW-Authenticate</c> (RFC 6750 section 3, RFC 9728 section 5.1).</summary>
    internal string Challenge(string? error, string? scope = null)
    {
        scope ??= error is null ? _read : null;
        string?[] parts =
        [
            error is null ? null : "error=\"" + error + "\"",
            scope is null ? null : "scope=\"" + scope + "\"",
            _metadata is null ? null : "resource_metadata=\"" + _metadata + "\"",
        ];
        return (Scheme + string.Join(", ", parts.OfType<string>())).TrimEnd();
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
                group = StreamableHttpTransport.ToolOf(message) is { } tool ? _application.GroupOf(tool) : ToolGroup.Write;
                break;
            case TaskMessages.Cancel:
                // Stopping a tool is as much as starting it. A task that is not there needs only what asking for it needs.
                group = message.TryGetProperty("params", out JsonElement parameters) && parameters.ValueKind == JsonValueKind.Object
                    && parameters.TryGetProperty(TaskMessages.TaskId, out JsonElement id) && id.ValueKind == JsonValueKind.String
                    ? _application.GroupOfTask(principal.Id, id.GetString()!) ?? ToolGroup.Read
                    : ToolGroup.Read;
                break;
            default:
                group = ToolGroup.Read;
                break;
        }

        string? needed = group switch
        {
            ToolGroup.Read => _read,
            ToolGroup.Export => _export,
            _ => _write,
        };
        return needed is null || principal.Scopes.Contains(needed, StringComparer.Ordinal) ? null : needed;
    }
}
