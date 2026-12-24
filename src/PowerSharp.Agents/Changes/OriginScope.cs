// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents;

/// <summary>
/// What the host knows about the origin of the changes that a call makes (FR-AGT-051). The host makes it when the call begins and gives it to the session as the
/// origin tag of each change; the change feed reads the tag back. The principal is not in it: it is always the owner of the session that made the change.
/// </summary>
internal readonly record struct OriginScope
{
    private const char Separator = ':';

    private OriginScope(ChangeOriginKind kind, ChangeChannel channel, string? runId, string? interactionId = null)
    {
        Kind = kind;
        Channel = channel;
        RunId = runId;
        InteractionId = interactionId;
    }

    /// <summary>Gets the origin of what the host does by itself.</summary>
    internal static OriginScope System { get; } = new(ChangeOriginKind.System, ChangeChannel.Api, null);

    internal ChangeOriginKind Kind { get; }

    internal ChangeChannel Channel { get; }

    internal string? RunId { get; }

    /// <summary>Gets the interaction in which a person has approved the change, or <see langword="null"/> (FR-AGT-141).</summary>
    internal string? InteractionId { get; }

    /// <summary>Makes the origin of what a person does through a front end.</summary>
    internal static OriginScope User(ChangeChannel channel)
    {
        return new OriginScope(ChangeOriginKind.User, channel, null);
    }

    /// <summary>Makes the origin of what an agent does: in a run of the host, or through a door that has no runs.</summary>
    internal static OriginScope Agent(ChangeChannel channel, string? runId = null, string? interactionId = null)
    {
        if (runId is not null && !EntityId.Is(runId, EntityKind.Run))
        {
            throw new ArgumentException("The value is not the ID of a run.", nameof(runId));
        }

        return interactionId is null || (runId is not null && EntityId.Is(interactionId, EntityKind.Interaction))
            ? new OriginScope(ChangeOriginKind.Agent, channel, runId, interactionId)
            : throw new ArgumentException("The value is not the ID of an interaction of a run.", nameof(interactionId));
    }

    /// <summary>Reads a tag. A change with a tag that the host did not write is one of the host itself: nobody else may name a person or a run.</summary>
    internal static OriginScope Parse(string? tag)
    {
        string[] parts = tag?.Split(Separator) ?? [];
        if (parts.Length is not (2 or 3 or 4) || Read<ChangeOriginKind>(parts[0]) is not { } kind || Read<ChangeChannel>(parts[1]) is not { } channel)
        {
            return System;
        }

        if (parts.Length == 2)
        {
            return new OriginScope(kind, channel, null);
        }

        bool isValid = kind == ChangeOriginKind.Agent && EntityId.Is(parts[2], EntityKind.Run) && (parts.Length == 3 || EntityId.Is(parts[3], EntityKind.Interaction));
        return isValid ? new OriginScope(kind, channel, parts[2], parts.Length == 4 ? parts[3] : null) : System;
    }

    /// <summary>Returns the tag: the kind, the channel, the run, if any, and the interaction that allowed the change, if any. It has no name of a person.</summary>
    internal string ToTag()
    {
        string tag = StateNames.Of(Kind) + Separator + StateNames.Of(Channel);
        return RunId is null ? tag : tag + Separator + RunId + (InteractionId is null ? string.Empty : Separator + InteractionId);
    }

    internal ChangeOrigin ToOrigin(Principal principal)
    {
        return new ChangeOrigin(Kind, Channel, RunId, principal);
    }

    private static T? Read<T>(string text)
        where T : struct, Enum
    {
        foreach (T value in Enum.GetValues<T>())
        {
            if (StateNames.Of(value) == text)
            {
                return value;
            }
        }

        return null;
    }
}
