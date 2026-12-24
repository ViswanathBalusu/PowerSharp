// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Http;
using PowerSharp.Agents;

namespace PowerSharp.AgentServer.Auth;

/// <summary>Who sent a request, as the token says.</summary>
/// <param name="Principal">The principal.</param>
/// <param name="Scopes">What the token allows.</param>
/// <param name="ExpiresAt">When the token ends, or <see langword="null"/> when it does not.</param>
internal sealed record ServerIdentity(Principal Principal, IReadOnlyCollection<string> Scopes, DateTimeOffset? ExpiresAt)
{
    /// <summary>Gets the identity of a request that has passed the authentication.</summary>
    internal static ServerIdentity Of(HttpContext context)
    {
        return context.Features.Get<ServerIdentity>() ?? throw new InvalidOperationException("The request was not authenticated.");
    }
}

/// <summary>Finds out who sent a token.</summary>
internal interface ITokenAuthentication
{
    /// <summary>Checks a token.</summary>
    /// <returns>The identity, or <see langword="null"/> when the token is not valid. An exception says that it could not be checked.</returns>
    ValueTask<ServerIdentity?> AuthenticateAsync(string token, CancellationToken cancellationToken);
}
