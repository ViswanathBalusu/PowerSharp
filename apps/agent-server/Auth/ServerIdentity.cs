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

    /// <summary>Cancels something that stays open when the token ends (D-149), because nobody checks the token again while it does.</summary>
    /// <returns>The timer to dispose with the source, or <see langword="null"/> when the token does not end.</returns>
    internal ITimer? CancelAtEnd(CancellationTokenSource source, TimeProvider clock)
    {
        if (ExpiresAt is not { } end)
        {
            return null;
        }

        TimeSpan left = end - clock.GetUtcNow();
        TimeSpan wait = left < TimeSpan.Zero ? TimeSpan.Zero : left > TimeSpan.FromDays(24) ? TimeSpan.FromDays(24) : left;
        return clock.CreateTimer(static state => Cancel((CancellationTokenSource)state!), source, wait, Timeout.InfiniteTimeSpan);

        static void Cancel(CancellationTokenSource source)
        {
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // It ended at the same time.
            }
        }
    }
}

/// <summary>Finds out who sent a token.</summary>
internal interface ITokenAuthentication
{
    /// <summary>Checks a token.</summary>
    /// <returns>The identity, or <see langword="null"/> when the token is not valid. An exception says that it could not be checked.</returns>
    ValueTask<ServerIdentity?> AuthenticateAsync(string token, CancellationToken cancellationToken);
}
