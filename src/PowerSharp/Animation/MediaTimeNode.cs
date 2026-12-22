// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>What a <see cref="MediaTimeNode"/> plays.</summary>
public enum MediaNodeKind
{
    /// <summary>A sound (<c>p:audio</c>).</summary>
    Audio,

    /// <summary>A video (<c>p:video</c>).</summary>
    Video,
}

/// <summary>Plays the media of a shape, or a sound, in the timing of a slide (<c>p:audio</c> or <c>p:video</c> with <c>p:cMediaNode</c>, FR-ANI-110, FR-ANI-111).</summary>
public sealed class MediaTimeNode : TimeNode
{
    private bool? _isNarration;
    private bool? _fullScreen;
    private Ratio? _volume;
    private bool? _mute;
    private uint? _numberOfSlides;
    private bool? _showWhenStopped;
    private AnimationTarget? _target;

    /// <summary>Initializes a node that is not part of a timing yet.</summary>
    /// <param name="kind">What it plays.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of the enumeration.</exception>
    public MediaTimeNode(MediaNodeKind kind)
        : base(isContainer: false)
    {
        ModelProperty.ThrowIfUndefined(kind, nameof(kind));
        Kind = kind;
    }

    /// <summary>Gets what the node plays.</summary>
    public MediaNodeKind Kind { get; }

    /// <summary>Gets or sets a value indicating whether the sound is the narration of the slide (<c>isNarration</c>); <see langword="null"/> means not declared, which is <see langword="false"/>.</summary>
    /// <exception cref="InvalidOperationException">The node plays a video.</exception>
    public bool? IsNarration
    {
        get => _isNarration;
        set
        {
            ThrowIfNot(MediaNodeKind.Audio, nameof(IsNarration), value);
            ModelProperty.Set(this, ref _isNarration, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether the video plays in full screen (<c>fullScrn</c>); <see langword="null"/> means not declared, which is <see langword="false"/>.</summary>
    /// <exception cref="InvalidOperationException">The node plays a sound.</exception>
    public bool? FullScreen
    {
        get => _fullScreen;
        set
        {
            ThrowIfNot(MediaNodeKind.Video, nameof(FullScreen), value);
            ModelProperty.Set(this, ref _fullScreen, value);
        }
    }

    /// <summary>Gets or sets the volume from 0% to 100% (<c>vol</c>); <see langword="null"/> means not declared, which is 50%.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 0% and 100%.</exception>
    public Ratio? Volume
    {
        get => _volume;
        set
        {
            if (value is { } volume && (volume < Ratio.Zero || volume > Ratio.One))
            {
                throw new ArgumentOutOfRangeException(nameof(value), volume, "The volume must be between 0% and 100%.");
            }

            ModelProperty.Set(this, ref _volume, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether the media is muted (<c>mute</c>); <see langword="null"/> means not declared, which is <see langword="false"/>.</summary>
    public bool? Mute
    {
        get => _mute;
        set => ModelProperty.Set(this, ref _mute, value);
    }

    /// <summary>Gets or sets the number of slides across which the media plays (<c>numSld</c>); <see langword="null"/> means not declared, which is 1.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is 0.</exception>
    public uint? NumberOfSlides
    {
        get => _numberOfSlides;
        set
        {
            ArgumentOutOfRangeException.ThrowIfZero(value ?? 1, nameof(value));
            ModelProperty.Set(this, ref _numberOfSlides, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether the shape is visible while the media does not play (<c>showWhenStopped</c>); <see langword="null"/> means not declared, which is <see langword="true"/>.</summary>
    public bool? ShowWhenStopped
    {
        get => _showWhenStopped;
        set => ModelProperty.Set(this, ref _showWhenStopped, value);
    }

    /// <summary>Gets or sets the shape with the media, or the sound (<c>p:tgtEl</c>). It is <see langword="null"/> for a node that has none yet, and for one whose target the file does not declare in a known way.</summary>
    public AnimationTarget? Target
    {
        get => _target;
        set => ModelProperty.Set(this, ref _target, value);
    }

    /// <summary>Finds the sound or video that the node plays, on the page that has the timing (FR-ANI-112).</summary>
    /// <returns>The frame, or <see langword="null"/> when the target is a sound or names no media frame of the page, and when the node is in the timing of no page.</returns>
    public PowerSharp.Media.MediaFrame? FindFrame()
    {
        return EffectNodes.ShapeOf(Target) is { } id && FindAncestor<SlideBase>() is { } page ? page.Shapes.FindById(id) as PowerSharp.Media.MediaFrame : null;
    }

    private void ThrowIfNot(MediaNodeKind kind, string property, bool? value)
    {
        if (value is not null && Kind != kind)
        {
            throw new InvalidOperationException(property + " belongs to a node that plays " + (kind == MediaNodeKind.Audio ? "a sound" : "a video") + ", and this one plays " + (Kind == MediaNodeKind.Audio ? "a sound." : "a video."));
        }
    }
}
