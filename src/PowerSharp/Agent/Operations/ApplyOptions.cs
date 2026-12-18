// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.History;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// How a batch of operations is applied (spec 38 section 6.2). The JSON request envelope carries the same five settings as
/// <c>atomic</c>, <c>dryRun</c>, <c>ifMatchVersion</c>, <c>returnDiff</c> and <c>lint</c> (FR-AIX-133); <see cref="RequestReader"/> maps
/// them one to one.
/// </summary>
/// <param name="Atomic">Whether the batch is all or nothing; otherwise each operation that fails is rolled back alone.</param>
/// <param name="DryRun">Whether the batch is validated and simulated only, leaving the deck unchanged.</param>
/// <param name="IfMatchVersion">The deck version the batch was made against, or <see langword="null"/>; another version rejects the batch (<c>PSA3801</c>).</param>
/// <param name="ReturnDiff">Whether the result carries a compact DeckView diff of the changed refs.</param>
/// <param name="Lint">Whether structural lint runs on the changed slides.</param>
public sealed record ApplyOptions(
    bool Atomic = true,
    bool DryRun = false,
    long? IfMatchVersion = null,
    bool ReturnDiff = true,
    bool Lint = true)
{
    private readonly string? _actor;

    /// <summary>Gets the options of a request that sets none: atomic, not a dry run, no version guard, with diff and lint.</summary>
    public static ApplyOptions Default { get; } = new();

    /// <summary>
    /// Gets the actor that the operation log records for the batch (spec 40 FR-ENH-260): who or what made the change, such as a user, an agent
    /// or a process, or <see langword="null"/> (the default) to record <c>OperationLogOptions.DefaultActor</c>. It is caller-supplied text of 1 to
    /// <c>OperationLogOptions.MaxActorLength</c> characters without control characters; the engine does not interpret it, and it has no effect
    /// when the operation log is off. It is not a member of the JSON request envelope: a host sets it with a <c>with</c> expression, or passes it to
    /// <see cref="OperationEngine.ApplyJson(Presentation, string, RequestLimits?, string?)"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The value is empty, too long, has a control character or is not well-formed UTF-16.</exception>
    public string? Actor
    {
        get => _actor;
        init
        {
            OperationLogOptions.CheckActor(value, nameof(Actor));
            _actor = value;
        }
    }
}
