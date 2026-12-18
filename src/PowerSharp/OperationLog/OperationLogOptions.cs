// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// The settings of the operation log of a presentation (spec 40 EN-14, FR-ENH-260). The log is opt-in:
/// <see cref="CreateOptions.EnableOperationLog"/> and <see cref="LoadOptions.EnableOperationLog"/> turn it on, and the <c>OperationLog</c>
/// member of those options carries these settings.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. The time of an entry comes from the <c>TimeProvider</c> of the
/// create or load options, so a fixed provider gives fixed timestamps.
/// </remarks>
public sealed record OperationLogOptions : OptionsBase
{
    /// <summary>The longest actor, in characters: 256.</summary>
    public const int MaxActorLength = 256;

    /// <summary>Gets the options of an operation log that sets nothing: no default actor.</summary>
    public static OperationLogOptions Default { get; } = new();

    /// <summary>
    /// Gets the actor that an entry records when the batch was applied without one (<c>ApplyOptions.Actor</c>), or <see langword="null"/> (the
    /// default) to record no actor. An actor names who or what made the change, such as a user, an agent or a process; the value is
    /// caller-supplied text of 1 to <see cref="MaxActorLength"/> characters without control characters and is never interpreted.
    /// </summary>
    public string? DefaultActor { get; init; }

    /// <summary>Checks an actor of the operation log: <see langword="null"/>, or 1 to <see cref="MaxActorLength"/> characters, well-formed UTF-16, no control characters.</summary>
    /// <param name="actor">The actor, or <see langword="null"/> for none.</param>
    /// <param name="parameterName">The name of the member that carries the actor, for the exception.</param>
    /// <exception cref="ArgumentException"><paramref name="actor"/> is empty, too long, has a control character or is not well-formed UTF-16.</exception>
    internal static void CheckActor(string? actor, string parameterName)
    {
        if (actor is null)
        {
            return;
        }

        if (actor.Length == 0)
        {
            throw new ArgumentException("The actor must not be empty; use null for no actor.", parameterName);
        }

        if (actor.Length > MaxActorLength)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The actor must have at most {MaxActorLength} characters, but has {actor.Length}."),
                parameterName);
        }

        for (int i = 0; i < actor.Length; i++)
        {
            char c = actor[i];
            if (char.IsControl(c))
            {
                throw new ArgumentException("The actor must not contain control characters.", parameterName);
            }

            if (char.IsHighSurrogate(c) && i + 1 < actor.Length && char.IsLowSurrogate(actor[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c))
            {
                throw new ArgumentException("The actor must be well-formed UTF-16 text.", parameterName);
            }
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><see cref="DefaultActor"/> is empty, longer than <see cref="MaxActorLength"/>, has a control character or is not well-formed UTF-16.</exception>
    public override void Validate()
    {
        CheckActor(DefaultActor, nameof(DefaultActor));
    }
}
