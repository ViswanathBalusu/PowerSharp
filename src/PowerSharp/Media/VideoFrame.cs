// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp.Media;

/// <summary>A picture that plays a video (<c>a:videoFile</c> or <c>a:quickTimeFile</c>, FR-MED-020); its picture is the poster.</summary>
public sealed partial class VideoFrame : MediaFrame
{
    internal VideoFrame(MediaSource source)
        : base(source)
    {
    }

    internal VideoFrame(Lazy<MediaSource>? read)
        : base(read)
    {
    }

    /// <summary>Gets <see cref="ShapeKind.Video"/>.</summary>
    public override ShapeKind Kind => ShapeKind.Video;

    /// <summary>Gets <see cref="MediaKind.Video"/>.</summary>
    public override MediaKind MediaKind => MediaKind.Video;

    private protected override MediaFrame CreateCopy(Lazy<MediaSource>? read)
    {
        var copy = new VideoFrame(read);
        CopyCaptionsTo(copy);
        return copy;
    }
}
