// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Mcp;

/// <summary>Checks the bearer tokens of the HTTP transport (FR-AIS-124). <see cref="JwtTokenValidator"/> is the built-in one.</summary>
/// <remarks>
/// An implementation must make sure that the token was issued for this server and for no other (RFC 8707), and is called concurrently. The server hands the
/// token to the validator and to nothing else: no tool, no session and no log gets it.
/// </remarks>
public interface IMcpTokenValidator
{
    /// <summary>Checks a token.</summary>
    /// <param name="token">The token, without the word <c>Bearer</c>.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Who the token stands for, or <see langword="null"/> when it is not valid. The client is not told why.</returns>
    ValueTask<McpPrincipal?> ValidateAsync(string token, CancellationToken cancellationToken);
}

/// <summary>Who a token stands for.</summary>
public sealed record McpPrincipal
{
    /// <summary>
    /// Gets the owner of the open decks: a text that is the same for each token of a subject and that no other subject can have. A subject is unique only for
    /// its issuer, so the issuer belongs into it.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>Gets the scopes that the token grants.</summary>
    public IReadOnlyCollection<string> Scopes { get; init; } = [];

    /// <summary>Gets when the token ends, or <see langword="null"/>. A subscription is closed then.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }
}
