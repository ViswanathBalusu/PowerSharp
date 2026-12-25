// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Media;

namespace PowerSharp.Rendering;

/// <summary>
/// Gives the frames of videos (FR-SCN-431). PowerSharp decodes no video: an application that has a decoder gives the frames as pictures. Several threads can call it at a time.
/// </summary>
public interface IVideoFrameSource
{
    /// <summary>Gets the frame that a video shows at a time.</summary>
    /// <param name="video">The video. Its <see cref="MediaFrame.Source"/> has the media.</param>
    /// <param name="time">The time from the start of the media, without its trim.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The bytes of a picture file such as a PNG or JPEG, or <see langword="null"/> when there is no frame, so that the poster is drawn.</returns>
    ReadOnlyMemory<byte>? GetFrame(VideoFrame video, TimeSpan time, CancellationToken cancellationToken);
}
