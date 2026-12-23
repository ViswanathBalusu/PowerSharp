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

    private OriginScope(ChangeOriginKind kind, ChangeChannel channel, string? runId)
    {
        Kind = kind;
        Channel = channel;
        RunId = runId;
    }

    /// <summary>Gets the origin of what the host does by itself.</summary>
    internal static OriginScope System { get; } = new(ChangeOriginKind.System, ChangeChannel.Api, null);

    internal ChangeOriginKind Kind { get; }

    internal ChangeChannel Channel { get; }

    internal string? RunId { get; }

    /// <summary>Makes the origin of what a person does through a front end.</summary>
    internal static OriginScope User(ChangeChannel channel)
    {
        return new OriginScope(ChangeOriginKind.User, channel, null);
    }

    /// <summary>Makes the origin of what an agent does: in a run of the host, or through a door that has no runs.</summary>
    internal static OriginScope Agent(ChangeChannel channel, string? runId = null)
    {
        return runId is null || EntityId.Is(runId, EntityKind.Run)
            ? new OriginScope(ChangeOriginKind.Agent, channel, runId)
            : throw new ArgumentException("The value is not the ID of a run.", nameof(runId));
    }

    /// <summary>Reads a tag. A change with a tag that the host did not write is one of the host itself: nobody else may name a person or a run.</summary>
    internal static OriginScope Parse(string? tag)
    {
        string[] parts = tag?.Split(Separator) ?? [];
        if (parts.Length is not (2 or 3) || Read<ChangeOriginKind>(parts[0]) is not { } kind || Read<ChangeChannel>(parts[1]) is not { } channel)
        {
            return System;
        }

        return parts.Length == 2
            ? new OriginScope(kind, channel, null)
            : kind == ChangeOriginKind.Agent && EntityId.Is(parts[2], EntityKind.Run) ? new OriginScope(kind, channel, parts[2]) : System;
    }

    /// <summary>Returns the tag: the kind, the channel and the run, if any. It has no name of a person.</summary>
    internal string ToTag()
    {
        string tag = StateNames.Of(Kind) + Separator + StateNames.Of(Channel);
        return RunId is null ? tag : tag + Separator + RunId;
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
