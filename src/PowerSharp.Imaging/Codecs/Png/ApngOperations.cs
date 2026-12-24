// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>What happens to the region of a frame before the next frame is drawn (APNG dispose_op; spec 14 section 6.4.5).</summary>
public enum ApngDispose
{
    /// <summary>The canvas keeps the frame.</summary>
    None = 0,

    /// <summary>The region of the frame is cleared to transparent.</summary>
    Background = 1,

    /// <summary>The region of the frame is restored to what it held before the frame was drawn.</summary>
    Previous = 2,
}

/// <summary>How a frame is combined with the canvas (APNG blend_op; spec 14 section 6.4.5).</summary>
public enum ApngBlend
{
    /// <summary>All four samples of the frame replace those of the canvas in the region.</summary>
    Source = 0,

    /// <summary>The frame is composited over the canvas with source-over, using its alpha.</summary>
    Over = 1,
}
