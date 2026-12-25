// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Media;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Maps <c>p:sndAc</c> (SR-ANI-200), and gives the audio of a transition or an effect its relationship (SR-ANI-201).</summary>
internal static class TransitionSoundMapping
{
    private static readonly XName s_action = AnimationXml.P + "sndAc";

    /// <summary>Reads the sound of a transition.</summary>
    /// <param name="transition">The <c>p:transition</c>.</param>
    /// <param name="findSound">Gives the audio that a relationship leads to.</param>
    /// <param name="report">Reports a relationship that leads to no audio (PS2012).</param>
    /// <returns>The sound, or <see langword="null"/> when there is none.</returns>
    public static TransitionSound? Read(XElement transition, Func<string, BlobId?>? findSound, Action<DiagnosticDescriptor, string>? report)
    {
        if (transition.Element(s_action) is not { } action)
        {
            return null;
        }

        if (action.Element(AnimationXml.P + "endSnd") is not null)
        {
            return new StopPreviousSound();
        }

        XElement? start = action.Element(AnimationXml.P + "stSnd");
        if (start?.Element(AnimationXml.P + "snd") is { } sound
            && sound.Attribute(AnimationXml.R + "embed")?.Value is { Length: > 0 } id
            && findSound?.Invoke(id) is { } audio)
        {
            return new StartTransitionSound(audio, sound.Attribute("name")?.Value ?? string.Empty, IsSet(sound, "builtIn"), IsSet(start, "loop"));
        }

        report?.Invoke(DiagnosticDescriptors.SoundOrMediaRelationshipMissing, "transition");
        return new KeptTransitionSound();
    }

    /// <summary>Replaces the sound of a transition.</summary>
    /// <param name="transition">The <c>p:transition</c>.</param>
    /// <param name="sound">The sound, or <see langword="null"/> for none.</param>
    /// <param name="addSound">Gives the relationship of an audio.</param>
    public static void Write(XElement transition, TransitionSound? sound, Func<BlobId, string>? addSound)
    {
        if (sound is KeptTransitionSound)
        {
            return;
        }

        transition.Elements(s_action).Remove();
        XElement? content = sound switch
        {
            StartTransitionSound start => new XElement(
                AnimationXml.P + "stSnd",
                start.Loop ? new XAttribute("loop", "1") : null,
                new XElement(
                    AnimationXml.P + "snd",
                    new XAttribute(AnimationXml.R + "embed", Add(start.Audio, addSound)),
                    new XAttribute("name", start.Name),
                    start.BuiltIn ? new XAttribute("builtIn", "1") : null)),
            StopPreviousSound => new XElement(AnimationXml.P + "endSnd"),
            _ => null,
        };
        if (content is null)
        {
            return;
        }

        var action = new XElement(s_action, content);
        if (transition.Element(AnimationXml.P + PptxNames.ExtLst) is { } extensions)
        {
            extensions.AddBeforeSelf(action);
        }
        else
        {
            transition.Add(action);
        }
    }

    /// <summary>Gets the relationship of an audio, through what the save gave the page.</summary>
    /// <param name="audio">The audio.</param>
    /// <param name="addSound">What the save gave the page.</param>
    /// <returns>The identifier.</returns>
    /// <exception cref="InvalidOperationException">The write has no way to add audio.</exception>
    public static string Add(BlobId audio, Func<BlobId, string>? addSound)
    {
        return addSound is null ? throw new InvalidOperationException("The write of the page has nothing that stores the audio of a sound.") : addSound(audio);
    }

    /// <summary>Gives a part a relationship to the part of an audio; two uses of the same bytes share one of each.</summary>
    /// <param name="presentation">The presentation, whose media hold the audio.</param>
    /// <param name="relationships">The relationships of the part.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <param name="audio">The audio.</param>
    /// <returns>The identifier.</returns>
    public static string AddRelationship(Presentation presentation, RelationshipCollection relationships, ClonedParts parts, BlobId audio)
    {
        MediaAsset asset = presentation.Media.FindOrAddAudio(audio);
        PartName part = parts.AddMedia(asset, isSound: true);
        foreach (Relationship existing in relationships.GetByType(HyperlinkMapper.AudioRelationshipType))
        {
            if (existing.TargetMode == TargetMode.Internal && existing.ResolvedTarget == part)
            {
                return existing.Id;
            }
        }

        return relationships.AddInternal(HyperlinkMapper.AudioRelationshipType, part).Id;
    }

    private static bool IsSet(XElement element, string name)
    {
        return element.Attribute(name) is { } attribute && TransitionElements.TryParseBoolean(attribute.Value, out bool value) && value;
    }
}
