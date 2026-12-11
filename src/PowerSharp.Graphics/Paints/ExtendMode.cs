// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// What a gradient paints where its parameter t lies outside [0, 1] (spec 03 section 4.3, FR-DLS-032).
/// </summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding. <see cref="Pad"/> is zero because it is the default.</remarks>
public enum ExtendMode
{
    /// <summary>The first stop color before t = 0 and the last stop color after t = 1. The default.</summary>
    Pad = 0,

    /// <summary>The gradient restarts at every whole t: the parameter becomes its fractional part.</summary>
    Repeat = 1,

    /// <summary>The gradient runs forward and backward in turn, so that its ends join without a jump.</summary>
    Reflect = 2,
}
