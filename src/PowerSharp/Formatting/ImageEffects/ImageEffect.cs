// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// One image effect of the ordered chain inside <c>a:blip</c> (spec 10 section 3.3, FR-FMT-052, FR-FMT-150). The 17 sealed effect
/// records derive from this closed base: <see cref="AlphaBiLevelEffect"/>, <see cref="AlphaCeilingEffect"/>, <see cref="AlphaFloorEffect"/>,
/// <see cref="AlphaInverseEffect"/>, <see cref="AlphaModulateEffect"/>, <see cref="AlphaModulateFixedEffect"/>, <see cref="AlphaReplaceEffect"/>,
/// <see cref="BiLevelEffect"/>, <see cref="BlurImageEffect"/>, <see cref="ColorChangeEffect"/>, <see cref="ColorReplaceEffect"/>,
/// <see cref="DuotoneEffect"/>, <see cref="FillOverlayImageEffect"/>, <see cref="GrayscaleEffect"/>, <see cref="HslEffect"/>,
/// <see cref="LuminanceEffect"/> and <see cref="TintEffect"/>. The effects are immutable records with value equality and apply in chain
/// order (FR-FMT-168).
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[ModelHierarchy]
public abstract record ImageEffect
{
    private protected ImageEffect()
    {
    }
}
