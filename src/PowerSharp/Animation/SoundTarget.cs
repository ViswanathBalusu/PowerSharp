// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Animation;

/// <summary>A sound that is embedded in the presentation (<c>p:sndTgt</c>, FR-ANI-096), as the sound of an effect names it. The target holds the identity of the audio, and never its bytes.</summary>
public sealed record SoundTarget : AnimationTarget
{
    /// <summary>Initializes a target for a sound.</summary>
    /// <param name="sound">The audio: <see cref="Media.MediaAsset.Data"/> of an asset of <see cref="PowerSharp.Presentation.Media"/>.</param>
    /// <param name="name">The name that applications show, for example the file name; <see langword="null"/> when it is not declared.</param>
    /// <param name="builtIn">Whether the sound is one that the application brings along; <see langword="null"/> when it is not declared.</param>
    /// <exception cref="ArgumentException"><paramref name="sound"/> is the default value.</exception>
    public SoundTarget(BlobId sound, string? name = null, bool? builtIn = null)
    {
        if (sound == default)
        {
            throw new ArgumentException("A sound target needs the audio. Add it to Presentation.Media and pass the Data of the asset.", nameof(sound));
        }

        Sound = sound;
        Name = name;
        BuiltIn = builtIn;
    }

    /// <summary>Gets the identity of the audio.</summary>
    public BlobId Sound { get; }

    /// <summary>Gets the name of the sound, or <see langword="null"/> when it is not declared.</summary>
    public string? Name { get; }

    /// <summary>Gets a value indicating whether the sound is one of the application, or <see langword="null"/> when it is not declared.</summary>
    public bool? BuiltIn { get; }
}
