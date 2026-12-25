// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.AspNetCore.Http;
using PowerSharp.Primitives;

namespace PowerSharp.Agents.AgUi;

/// <summary>The settings of an AG-UI endpoint (<see cref="AgUiEndpointRouteBuilderExtensions.MapPowerSharpAgUi"/>). The limits on requests are those of the host.</summary>
public sealed record AgUiOptions : OptionsBase
{
    /// <summary>The longest <see cref="HeartbeatInterval"/>: a proxy between the server and the client may close a stream that is silent for longer (FR-AGT-214).</summary>
    public static readonly TimeSpan MaxHeartbeatInterval = TimeSpan.FromSeconds(15);

    /// <summary>Gets the defaults.</summary>
    public static AgUiOptions Default { get; } = new();

    /// <summary>Gets what makes the principal of a request from the user that the application has authenticated. A request without one is answered with 401.</summary>
    public IPrincipalAccessor PrincipalAccessor { get; init; } = ClaimPrincipalAccessor.Default;

    /// <summary>
    /// Gets what tells until when the sign-in of a request lasts, or <see langword="null"/>, the default, when no sign-in ends. It answers <see langword="null"/> for one that does not. A run that
    /// still works then ends, and the last event of its stream is a <c>RUN_ERROR</c> that says why (<see cref="RunRequest.WorkUntil"/>).
    /// </summary>
    public Func<HttpContext, DateTimeOffset?>? WorkUntil { get; init; }

    /// <summary>Gets how long a stream is silent before it gets a comment line, which clients skip. The default, and the longest, is 15 seconds.</summary>
    public TimeSpan HeartbeatInterval { get; init; } = MaxHeartbeatInterval;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(PrincipalAccessor, nameof(PrincipalAccessor));
        if (HeartbeatInterval < TimeSpan.FromMilliseconds(1) || HeartbeatInterval > MaxHeartbeatInterval)
        {
            ThrowInvalid(nameof(HeartbeatInterval), "The interval is at least a millisecond and at most 15 seconds.");
        }
    }
}
