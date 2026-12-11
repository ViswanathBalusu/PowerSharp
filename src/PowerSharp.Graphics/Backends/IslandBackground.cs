// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Backends;

/// <summary>What a raster island contains besides the commands of its request (spec 03 section 5.2, FR-DLS-076).</summary>
/// <remarks>The numeric values are stable.</remarks>
public enum IslandBackground
{
    /// <summary>Nothing: the island is transparent wherever the requested commands draw nothing. The default; used for layers with effects and soft masks.</summary>
    Transparent = 0,

    /// <summary>The background color of the display list is drawn first, then the requested commands; used to rasterize a whole page.</summary>
    PageBackground = 1,

    /// <summary>
    /// The backdrop under the layer is drawn first: the page background and the earlier commands of the page whose bounds intersect the
    /// island, entering the scopes that are open at the first requested command, so that the layer is composited with its blend mode
    /// against what is under it. Used for blend-mode fallbacks.
    /// </summary>
    Backdrop = 2,
}
