// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Ai;
using PowerSharp.Mcp.Sandbox;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Mcp;

/// <summary>The limits of a server in one place (FR-AIS-131), for <see cref="McpServerBuilder.UseLimits"/>.</summary>
public sealed record McpServerLimits : OptionsBase
{
    /// <summary>Gets the defaults.</summary>
    public static McpServerLimits Default { get; } = new();

    /// <summary>Gets the most decks that one principal has open at once, 8 by default. Sessions of a provider of the host have their own limit.</summary>
    public int MaxOpenDecks { get; init; } = PresentationSessionOptions.DefaultMaxOpenDecks;

    /// <summary>Gets the most bytes of a file that is opened, 512 MiB by default.</summary>
    public long MaxFileBytes { get; init; } = SessionLimits.MaxFileBytes;

    /// <summary>Gets the most pixels of an image, 16,000,000 by default.</summary>
    public long MaxRenderPixels { get; init; } = ToolsetOptions.DefaultMaxRenderPixels;

    /// <summary>Gets the most estimated tokens of a result, 16,000 by default.</summary>
    public int MaxResultTokens { get; init; } = ToolsetOptions.DefaultMaxResultTokens;

    /// <summary>Gets how long a call may take, 60 seconds by default, or <see cref="Timeout.InfiniteTimeSpan"/>. It takes the place of <see cref="ResourceLimits.MaxDuration"/>.</summary>
    public TimeSpan CallTimeout { get; init; } = SessionLimits.DefaultCallTimeout;

    /// <summary>Gets how long a deck stays open that nobody uses, 30 minutes by default, or <see cref="Timeout.InfiniteTimeSpan"/>.</summary>
    public TimeSpan DeckIdleTimeout { get; init; } = SessionLimits.DefaultIdleTimeout;

    /// <summary>
    /// Gets the limits for the content of files, <see cref="ResourceLimits.Untrusted"/> by default (FR-DIA-132). <see cref="MaxFileBytes"/> takes the place of
    /// <see cref="ResourceLimits.MaxInputBytes"/>.
    /// </summary>
    public ResourceLimits Content { get; init; } = ResourceLimits.Untrusted;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireAtLeast(MaxOpenDecks, 1, nameof(MaxOpenDecks));
        RequireAtLeast(MaxFileBytes, 1, nameof(MaxFileBytes));
        RequireAtLeast(MaxRenderPixels, 1, nameof(MaxRenderPixels));
        RequireAtLeast(MaxResultTokens, 256, nameof(MaxResultTokens));
        PowerSharpMcpServerOptions.RequireDuration(CallTimeout, nameof(CallTimeout));
        PowerSharpMcpServerOptions.RequireDuration(DeckIdleTimeout, nameof(DeckIdleTimeout));
        RequireNotNull(Content, nameof(Content));
        Content.Validate();
    }

    /// <summary>Puts the limits where the server reads them.</summary>
    internal PowerSharpMcpServerOptions ApplyTo(PowerSharpMcpServerOptions options)
    {
        TimeSpan? duration = CallTimeout == Timeout.InfiniteTimeSpan ? null : CallTimeout;
        return options with
        {
            Session = options.Session with { MaxOpenDecks = MaxOpenDecks, Limits = Content with { MaxInputBytes = MaxFileBytes, MaxDuration = duration } },
            Tools = options.Tools with { MaxRenderPixels = MaxRenderPixels, MaxResultTokens = MaxResultTokens },
            CallTimeout = CallTimeout,
            DeckIdleTimeout = DeckIdleTimeout,
        };
    }
}
