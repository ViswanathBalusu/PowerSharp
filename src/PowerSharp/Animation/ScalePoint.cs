// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// A pair of scale factors of a scale behavior (<c>p:by</c>, <c>p:from</c> and <c>p:to</c> of <c>p:animScale</c>, <c>CT_TLPoint</c>, spec
/// 20 section 3.5, FR-ANI-070, SR-ANI-068): the horizontal and the vertical factor as ratios, where <see cref="Ratio.One"/> (100,000) is
/// 100 percent, the unscaled size.
/// </summary>
/// <remarks>
/// A negative factor is valid and mirrors the shape about the corresponding axis (FR-ANI-070); a factor of 0 collapses it. The values
/// are kept exactly as created or read. The default value is a scale of 0 percent in both directions.
/// </remarks>
/// <param name="X">The horizontal scale factor; 100,000 is 100 percent.</param>
/// <param name="Y">The vertical scale factor; 100,000 is 100 percent.</param>
public readonly record struct ScalePoint(Ratio X, Ratio Y);
