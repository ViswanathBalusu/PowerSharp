// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp;

/// <summary>
/// The size a pane of the normal view returns to when it is restored (<c>p:restoredLeft</c> and <c>p:restoredTop</c>,
/// <c>CT_NormalViewPortion</c> of ECMA-376 part 1 section 19.2.2, spec 07 FR-DOM-241, SR-DOM-091): its share of the window and
/// whether the editor adjusts it automatically.
/// </summary>
/// <remarks>
/// <see cref="NormalViewProperties"/> checks that the size is in <c>ST_PositiveFixedPercentage</c>, 0 to 100 percent, when the
/// region is assigned.
/// </remarks>
/// <param name="Size">The share of the window (<c>sz</c>): 100,000 is 100 percent.</param>
/// <param name="AutoAdjust">The declared <c>autoAdjust</c>, or <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.</param>
public readonly record struct RestoredRegion(Ratio Size, bool? AutoAdjust = null)
{
    /// <summary>Gets <see cref="AutoAdjust"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveAutoAdjust => AutoAdjust ?? true;
}
