// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Http;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;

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

    /// <summary>
    /// Gets until when the agent may work for a request. D-149 is pending; this is the one place that has its default: a run ends with the token that let it work, whether or not
    /// somebody listens. To let runs go on without a token up to the limit for unattended ones, this has to be <see langword="null"/>.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="options">The options, which name the scopes.</param>
    /// <returns>The end, <see langword="null"/> for none, or the beginning of time when the token does not allow what the agent does.</returns>
    internal static DateTimeOffset? WorkUntil(HttpContext context, ServerOptions options)
    {
        ServerIdentity identity = Of(context);
        return new ScopePolicy(options).Missing(identity, AccessGroups.Read | AccessGroups.Write | AccessGroups.Export).Length == 0 ? identity.ExpiresAt : DateTimeOffset.MinValue;
    }

    /// <summary>Cancels something that stays open when the token ends (D-149), because nobody checks the token again while it does.</summary>
    /// <param name="source">What is cancelled.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="grace">How much later it is cancelled, so that the answer can still say what ended with the token.</param>
    /// <returns>The timer to dispose with the source, or <see langword="null"/> when the token does not end.</returns>
    internal ITimer? CancelAtEnd(CancellationTokenSource source, TimeProvider clock, TimeSpan grace = default)
    {
        if (ExpiresAt is not { } end)
        {
            return null;
        }

        TimeSpan left = end - clock.GetUtcNow() + grace;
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
