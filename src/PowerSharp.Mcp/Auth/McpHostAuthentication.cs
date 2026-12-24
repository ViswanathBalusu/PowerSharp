// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.AspNetCore.Http;
using PowerSharp.Primitives;

namespace PowerSharp.Mcp;

/// <summary>
/// The settings for an application that checks the tokens of all its requests itself, before the MCP endpoint is called (FR-AGT-365). It takes the place of
/// <see cref="McpAuthorizationOptions"/>: the endpoint reads no token and publishes no metadata, but it still enforces the scopes, because only it knows what a tool does.
/// </summary>
public sealed record McpHostAuthentication : OptionsBase
{
    /// <summary>
    /// Gets what tells who has sent a request, or <see langword="null"/> when nobody checked it, which the endpoint answers with 401. It must read what the application has found out,
    /// and never a header or anything else that a client can set.
    /// </summary>
    public required Func<HttpContext, McpPrincipal?> PrincipalOf { get; init; }

    /// <summary>Gets the scope for reading decks and for tools that change nothing, or <see langword="null"/>, the default, when it is enough to be known.</summary>
    public string? ReadScope { get; init; }

    /// <summary>Gets the scope for tools that change decks and for tools of the host, or <see langword="null"/>, the default, when it is enough to be known.</summary>
    public string? WriteScope { get; init; }

    /// <summary>Gets the scope for tools that write files, or <see langword="null"/>, the default, when it is enough to be known.</summary>
    public string? ExportScope { get; init; }

    /// <summary>Gets the address of the protected-resource metadata of the application (RFC 9728) for the <c>WWW-Authenticate</c> header, or <see langword="null"/> when it has none.</summary>
    public Uri? ResourceMetadata { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(PrincipalOf, nameof(PrincipalOf));
        McpAuthorizationOptions.RequireScope(ReadScope, nameof(ReadScope));
        McpAuthorizationOptions.RequireScope(WriteScope, nameof(WriteScope));
        McpAuthorizationOptions.RequireScope(ExportScope, nameof(ExportScope));
        if (ResourceMetadata is { } metadata && (!metadata.IsAbsoluteUri || metadata.AbsoluteUri.Contains('"', StringComparison.Ordinal)))
        {
            ThrowInvalid(nameof(ResourceMetadata), "The value must be an absolute URI.");
        }
    }
}
