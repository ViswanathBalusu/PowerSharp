// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Transitions;

/// <summary>What a transition does with sound (<c>p:sndAc</c>, FR-ANI-307): it starts a sound (<see cref="StartTransitionSound"/>) or stops the one that plays (<see cref="StopPreviousSound"/>).</summary>
[ModelHierarchy]
public abstract record TransitionSound
{
    private protected TransitionSound()
    {
    }
}

/// <summary>The transition starts a sound (<c>p:stSnd</c>).</summary>
/// <param name="Audio">The bytes, which are media of the presentation: add them with <see cref="PowerSharp.Media.MediaAssetCollection.Add(System.ReadOnlyMemory{byte}, string?, string?)"/> and take <see cref="PowerSharp.Media.MediaAsset.Data"/>.</param>
/// <param name="Name">The name that PowerPoint shows, for example <c>chime.wav</c>.</param>
/// <param name="BuiltIn">Whether the sound is one of those that come with PowerPoint.</param>
/// <param name="Loop">Whether the sound repeats until the next one.</param>
public sealed record StartTransitionSound(BlobId Audio, string Name, bool BuiltIn = false, bool Loop = false) : TransitionSound;

/// <summary>The transition stops the sound of a slide before it (<c>p:endSnd</c>).</summary>
public sealed record StopPreviousSound : TransitionSound;

/// <summary>A <c>p:sndAc</c> whose audio the file does not hold (PS2012). It is written back as it was read while the transition stays on its page.</summary>
internal sealed record KeptTransitionSound : TransitionSound;
