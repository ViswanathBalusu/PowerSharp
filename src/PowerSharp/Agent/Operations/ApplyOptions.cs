// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives.Progress;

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
/// <param name="Lint">Whether structural lint runs on the changed slides and <see cref="ApplyResult.Lint"/> holds its findings.</param>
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

    /// <summary>
    /// Gets the handler that receives the progress of the batch (FR-AIX-143, FR-DIA-210), or <see langword="null"/> (the default) for none. It is
    /// called on the thread that applies the batch: with fraction 0 when the operations start, after each operation and from inside long
    /// operations, throttled as FR-DIA-212 says, and with fraction 1 just before a batch that succeeded is committed. A batch that is rejected or
    /// cancelled never reports 1. An exception of the handler ends the batch: it is rolled back and the exception propagates out of
    /// <c>Apply</c>. Like <see cref="Actor"/>, it is not a member of the JSON request envelope. The handler must not change the presentation.
    /// </summary>
    public IProgress<ProgressInfo>? Progress { get; init; }

    /// <summary>
    /// Gets what reads the paths that operations name, such as the source of <c>addMedia</c>, or <see langword="null"/>, which fails those operations. The library opens no file by itself.
    /// </summary>
    public PowerSharp.Primitives.Resources.IResourceResolver? Resources { get; init; }

    /// <summary>
    /// Gets the other decks of the session by handle, which <c>importSlides</c> reads slides from (FR-DOM-404), or <see langword="null"/> when there is none. The batch reads them and leaves them open.
    /// </summary>
    public IReadOnlyDictionary<string, Presentation>? SourceDecks { get; init; }

    /// <summary>
    /// Gets the layout services that operations such as <c>autoFitTable</c> use, such as those of the rendering package. Like <see cref="Actor"/>, it is
    /// not a member of the JSON request envelope.
    /// </summary>
    public PowerSharp.Formats.LayoutServices Layout { get; init; } = PowerSharp.Formats.LayoutServices.None;

    /// <summary>
    /// Gets what finds the passwords that operations such as <c>setPassword</c> name with a <c>secretRef</c> (FR-SEC-302), or <see langword="null"/>, which fails those operations with
    /// <c>PSA3201</c>. Like <see cref="Actor"/>, it is not a member of the JSON request envelope: an operation never has the password itself.
    /// </summary>
    public PowerSharp.Security.ISecretProvider? Secrets { get; init; }

    /// <summary>
    /// Gets what finds the certificates that <c>signPresentation</c> names with a <c>certificateRef</c> (FR-SEC-302), or <see langword="null"/>, which fails that operation with <c>PSA3202</c>.
    /// </summary>
    public PowerSharp.Security.ICertificateProvider? Certificates { get; init; }

    /// <summary>
    /// Gets what stamps the time on a signature of the level <c>baselineT</c>, or <see langword="null"/>, which fails such a request with <c>PSA3207</c>. The library makes no network call by itself.
    /// </summary>
    public PowerSharp.Security.ITimestampClient? Timestamps { get; init; }

    internal HostSecurityServices Host => new(Secrets, Certificates, Timestamps);

    /// <summary>
    /// Gets what is called in the transaction of a batch that is about to be committed, with the results of its operations, or <see langword="null"/>. What it changes is part of the batch,
    /// and of its undo, and an exception takes the batch back and goes through to the caller. It is not called for a dry run, nor for a batch that is rejected or changes nothing.
    /// </summary>
    internal Action<Presentation, IReadOnlyList<OperationResult>>? Committing { get; init; }

    /// <summary>Gets the clock of the progress throttle, for tests; <see langword="null"/> means the system clock.</summary>
    internal TimeProvider? TimeProvider { get; init; }
}
