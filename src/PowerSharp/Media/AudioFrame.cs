// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp.Media;

/// <summary>A picture that plays a sound (<c>a:audioFile</c>, <c>a:wavAudioFile</c> or <c>a:audioCd</c>, FR-MED-021); its picture is the icon.</summary>
public sealed class AudioFrame : MediaFrame
{
    internal AudioFrame(MediaSource source)
        : base(source)
    {
    }

    internal AudioFrame(Lazy<MediaSource>? read)
        : base(read)
    {
    }

    /// <summary>Gets <see cref="ShapeKind.Audio"/>.</summary>
    /// <remarks>Maps to <c>a:audioFile</c>, <c>a:wavAudioFile</c> and <c>a:audioCd</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public override ShapeKind Kind => ShapeKind.Audio;

    /// <summary>Gets <see cref="MediaKind.Audio"/>.</summary>
    /// <remarks>Maps to <c>a:audioFile</c>, <c>a:wavAudioFile</c> and <c>a:audioCd</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public override MediaKind MediaKind => MediaKind.Audio;

    /// <summary>Gets or sets the tracks of an audio CD that the frame plays: the range of its <see cref="CdAudio"/> source. Setting a range replaces the source.</summary>
    /// <value>The range, or <see langword="null"/> when the source is another one.</value>
    /// <exception cref="ArgumentOutOfRangeException">The range is not valid (<see cref="CdAudio"/>).</exception>
    /// <exception cref="InvalidOperationException">The value is <see langword="null"/> while the source is CD audio; a frame always has a source, so set <see cref="MediaFrame.Source"/> instead.</exception>
    /// <remarks>Maps to <c>a:audioCd/a:st</c> and <c>a:audioCd/a:end</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public AudioCdRange? CdRange
    {
        get => (Source as CdAudio)?.Range;
        set
        {
            if (value is { } range)
            {
                Source = new CdAudio(range);
            }
            else if (Source is CdAudio)
            {
                throw new InvalidOperationException("A media frame always has a source. Set Source to replace the CD audio.");
            }
        }
    }

    private protected override MediaFrame CreateCopy(Lazy<MediaSource>? read)
    {
        return new AudioFrame(read);
    }
}
