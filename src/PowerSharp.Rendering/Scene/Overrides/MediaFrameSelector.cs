// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Media;

namespace PowerSharp.Rendering.Scene;

/// <summary>Chooses what a video shows: its frame at the time of the scene, or its poster (FR-SCN-431).</summary>
internal static class MediaFrameSelector
{
    /// <summary>Gets the picture of the frame, placed and changed as the poster is, or <see langword="null"/> when the poster is drawn.</summary>
    internal static PictureFill? Select(ElementContext element)
    {
        PageBuildState page = element.Page;
        if (element.Shape is not VideoFrame video || page.Options.Overrides?.MediaTime is not { } time || page.Options.Contributors.VideoFrames is not { } source)
        {
            return null;
        }

        Uri? link = page.Request.Caches.LinkedImages.AddFrame(page, source, video, time);
        return link is null ? null : video.Fill with { Blip = new Blip(link: link, effects: video.Fill.Blip.Effects) };
    }
}
