// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Media;

/// <summary>A picture that plays a video (<c>a:videoFile</c> or <c>a:quickTimeFile</c>, FR-MED-020); its picture is the poster.</summary>
public sealed class VideoFrame : MediaFrame
{
    internal VideoFrame(MediaSource source)
        : base(source)
    {
    }

    /// <summary>Gets <see cref="ShapeKind.Video"/>.</summary>
    public override ShapeKind Kind => ShapeKind.Video;

    /// <summary>Gets <see cref="MediaKind.Video"/>.</summary>
    public override MediaKind MediaKind => MediaKind.Video;

    private protected override MediaFrame CreateCopy(MediaSource source)
    {
        return new VideoFrame(source);
    }
}
