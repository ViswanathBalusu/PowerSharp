// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Media;

/// <summary>A picture that plays a sound (<c>a:audioFile</c>, <c>a:wavAudioFile</c> or <c>a:audioCd</c>, FR-MED-021); its picture is the icon.</summary>
public sealed class AudioFrame : MediaFrame
{
    internal AudioFrame()
    {
    }

    /// <summary>Gets <see cref="ShapeKind.Audio"/>.</summary>
    public override ShapeKind Kind => ShapeKind.Audio;

    /// <summary>Gets <see cref="MediaKind.Audio"/>.</summary>
    public override MediaKind MediaKind => MediaKind.Audio;

    private protected override MediaFrame CreateCopy()
    {
        return new AudioFrame();
    }
}
