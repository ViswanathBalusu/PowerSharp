// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>What a <see cref="TimelineEvent"/> asks for.</summary>
public enum TimelineEventKind
{
    /// <summary>A command to a sound or video: <see cref="TimelineEvent.MediaCommand"/>.</summary>
    MediaCommand,

    /// <summary>A verb of an embedded object, by its number: <see cref="TimelineEvent.Command"/>.</summary>
    OleVerb,

    /// <summary>A command that is none of the others: <see cref="TimelineEvent.Command"/>.</summary>
    Command,

    /// <summary>A sound that belongs to an effect: <see cref="TimelineEvent.Sound"/>.</summary>
    Sound,

    /// <summary>The end of every sound that belongs to an effect.</summary>
    StopSounds,

    /// <summary>The start of a sound or video of the slide.</summary>
    MediaStart,
}

/// <summary>Something that the timing of a slide starts and that is not a picture (FR-ANI-420). PowerSharp does not play or run it (FR-ANI-810). The record is immutable.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Step">The click step in which it happens.</param>
/// <param name="Offset">The time since the start of the step.</param>
/// <param name="TimeNodeId">The ID of the time node, 0 for a node without one.</param>
/// <param name="ShapeId">The ID of the shape that it is for, or <see langword="null"/>.</param>
public sealed record TimelineEvent(TimelineEventKind Kind, int Step, TimeSpan Offset, uint TimeNodeId, uint? ShapeId = null)
{
    /// <summary>Gets the command as the file has it, or <see langword="null"/>.</summary>
    public string? Command { get; init; }

    /// <summary>Gets the command to a sound or video, or <see langword="null"/>.</summary>
    public MediaCommand? MediaCommand { get; init; }

    /// <summary>Gets the sound of an effect, or <see langword="null"/>.</summary>
    public SoundTarget? Sound { get; init; }
}

/// <summary>What a node asks for each time it starts.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="ShapeId">The shape.</param>
/// <param name="Command">The command.</param>
/// <param name="MediaCommand">The command to a sound or video.</param>
/// <param name="Sound">The sound.</param>
internal sealed record TimelineEventSource(TimelineEventKind Kind, uint? ShapeId, string? Command = null, MediaCommand? MediaCommand = null, SoundTarget? Sound = null)
{
    // The command of an effect that stops what plays, as PowerPoint writes it.
    private const string StopAudio = "onstopaudio";

    /// <summary>Gets what a node asks for.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The source, or <see langword="null"/> for a node that only changes the picture.</returns>
    public static TimelineEventSource? Of(TimeNode node)
    {
        switch (node)
        {
            case CommandBehavior command:
                uint? shape = EffectNodes.ShapeOf(command.GetEffectiveTarget());
                return command.Kind == CommandKind.Event && string.Equals(command.Command, StopAudio, StringComparison.OrdinalIgnoreCase) ? new TimelineEventSource(TimelineEventKind.StopSounds, null, command.Command)
                    : command.TryGetMediaCommand(out MediaCommand media) ? new TimelineEventSource(TimelineEventKind.MediaCommand, shape, command.Command, media)
                    : new TimelineEventSource(command.VerbIndex is null ? TimelineEventKind.Command : TimelineEventKind.OleVerb, shape, command.Command);
            case MediaTimeNode { Target: SoundTarget sound }:
                return new TimelineEventSource(TimelineEventKind.Sound, null, Sound: sound);
            case MediaTimeNode start:
                return new TimelineEventSource(TimelineEventKind.MediaStart, EffectNodes.ShapeOf(start.Target));
            default:
                return null;
        }
    }

    /// <summary>Makes the event of one start.</summary>
    /// <param name="node">The node.</param>
    /// <param name="step">The click step.</param>
    /// <param name="milliseconds">The time since the start of the step.</param>
    /// <returns>The event.</returns>
    public TimelineEvent At(TimeGraphNode node, int step, double milliseconds)
    {
        return new TimelineEvent(Kind, step, TimelineTime.ToTimeSpan(milliseconds), node.Id, ShapeId) { Command = Command, MediaCommand = MediaCommand, Sound = Sound };
    }
}
