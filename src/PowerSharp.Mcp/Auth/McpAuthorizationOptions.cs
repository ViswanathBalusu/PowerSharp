// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.Mcp;

/// <summary>The settings of the HTTP transport as an OAuth 2.1 resource server (FR-AIS-123 to FR-AIS-125).</summary>
public sealed record McpAuthorizationOptions : OptionsBase
{
    /// <summary>Gets the URI of the endpoint as clients see it, such as <c>https://slides.example.com/mcp</c>. Tokens must be issued for exactly this resource.</summary>
    public required Uri Resource { get; init; }

    /// <summary>Gets the issuers of the authorization servers that issue the tokens. The metadata names them to the clients.</summary>
    public required IReadOnlyList<Uri> AuthorizationServers { get; init; }

    /// <summary>Gets what checks the tokens, for example a <see cref="JwtTokenValidator"/>.</summary>
    public required IMcpTokenValidator Validator { get; init; }

    /// <summary>Gets the scope for reading decks and for tools that change nothing, or <see langword="null"/> when a valid token is enough.</summary>
    public string? ReadScope { get; init; } = "slides:read";

    /// <summary>Gets the scope for tools that change decks and for tools of the host, or <see langword="null"/> when a valid token is enough.</summary>
    public string? WriteScope { get; init; } = "slides:write";

    /// <summary>Gets the scope for tools that write files, such as <c>save_presentation</c>, or <see langword="null"/> when a valid token is enough.</summary>
    public string? ExportScope { get; init; } = "slides:export";

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Resource, nameof(Resource));
        RequireNotNull(AuthorizationServers, nameof(AuthorizationServers));
        RequireNotNull(Validator, nameof(Validator));
        RequireSecure(Resource, nameof(Resource));
        if (AuthorizationServers.Count == 0)
        {
            ThrowInvalid(nameof(AuthorizationServers), "AuthorizationServers names at least one issuer.");
        }

        foreach (Uri server in AuthorizationServers)
        {
            RequireSecure(server, nameof(AuthorizationServers));
        }

        RequireScope(ReadScope, nameof(ReadScope));
        RequireScope(WriteScope, nameof(WriteScope));
        RequireScope(ExportScope, nameof(ExportScope));
    }

    private static void RequireSecure(Uri uri, string name)
    {
        if (!uri.IsAbsoluteUri || (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.UserInfo.Length > 0)
        {
            ThrowInvalid(name, "The value must be an absolute https URI without a query, a fragment or a user; http is allowed for loopback.");
        }
    }

    // The characters of RFC 6749 section 3.3, which are safe in a quoted header value.
    internal static void RequireScope(string? scope, string name)
    {
        if (scope is not null && (scope.Length == 0 || scope.AsSpan().ContainsAnyExceptInRange('!', '~') || scope.AsSpan().ContainsAny('"', '\\')))
        {
            ThrowInvalid(name, "A scope has printable ASCII characters without a space, a quotation mark or a backslash.");
        }
    }
}
