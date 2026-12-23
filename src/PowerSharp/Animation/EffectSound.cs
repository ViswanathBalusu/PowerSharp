// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Animation;

/// <summary>What an effect does with sound when it starts (FR-ANI-212): a <see cref="StartEffectSound"/> or a <see cref="StopPreviousEffectSound"/>.</summary>
[ModelHierarchy]
public abstract record EffectSound
{
    private protected EffectSound()
    {
    }

    // The nodes are those that PowerPoint writes (slides "sound ..." of team-authored/animations-builds; docs/animation/preset-capture.md).
    internal static EffectSound? Read(TimeNode effect)
    {
        return effect.SubNodesOrNull?.FirstOrDefault(IsSound) switch
        {
            MediaTimeNode { Target: SoundTarget sound } => new StartEffectSound(sound.Sound, sound.Name ?? string.Empty, sound.BuiltIn == true),
            CommandBehavior => new StopPreviousEffectSound(),
            _ => null,
        };
    }

    internal static void Write(TimeNode effect, EffectSound? sound)
    {
        foreach (TimeNode old in (effect.SubNodesOrNull ?? Enumerable.Empty<TimeNode>()).Where(IsSound).ToArray())
        {
            _ = effect.SubNodes.Remove(old);
        }

        TimeNode node;
        switch (sound)
        {
            case StartEffectSound start:
                node = new MediaTimeNode(MediaNodeKind.Audio) { Target = new SoundTarget(start.Audio, start.Name, start.BuiltIn ? true : null) };
                node.Timing.EndConditions.Add(new TimeCondition(TriggerEvent.OnStopAudio, TimeValue.Zero, ElementReference.ForSlide()));
                break;
            case StopPreviousEffectSound:
                node = new CommandBehavior { Kind = CommandKind.Event, Command = StopCommand, Target = new SlideTarget() };
                break;
            default:
                return;
        }

        node.Timing.Display = false;
        node.Timing.MasterRelation = MasterRelation.SameClick;
        node.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.Begin, TimeValue.Zero, new TimeNodeReference(effect.Timing.Id)));
        effect.SubNodes.Insert(0, node);
    }

    private static bool IsSound(TimeNode node)
    {
        return node is MediaTimeNode { Kind: MediaNodeKind.Audio, Target: SoundTarget or null } or CommandBehavior { Kind: CommandKind.Event, Command: StopCommand };
    }

    private const string StopCommand = "onstopaudio";
}

/// <summary>Plays a sound.</summary>
public sealed record StartEffectSound : EffectSound
{
    /// <summary>Makes a sound.</summary>
    /// <param name="audio">The audio: the <c>Data</c> of an asset of <see cref="Presentation.Media"/>. PowerSharp has no sound files, so the audio is needed for the sounds that PowerPoint has too.</param>
    /// <param name="name">The name that PowerPoint shows.</param>
    /// <param name="builtIn">Whether it is one of the sounds of PowerPoint.</param>
    /// <exception cref="ArgumentException">There is no audio.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public StartEffectSound(BlobId audio, string name, bool builtIn = false)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (audio == default)
        {
            throw new ArgumentException("The sound '" + name + "' needs its audio. Add it to Presentation.Media and pass the Data of the asset.", nameof(audio));
        }

        Audio = audio;
        Name = name;
        BuiltIn = builtIn;
    }

    /// <summary>Gets the audio.</summary>
    public BlobId Audio { get; }

    /// <summary>Gets the name.</summary>
    public string Name { get; }

    /// <summary>Gets whether it is one of the sounds of PowerPoint.</summary>
    public bool BuiltIn { get; }
}

/// <summary>Stops the sound that plays.</summary>
public sealed record StopPreviousEffectSound : EffectSound;
