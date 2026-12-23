// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>The background of a page after inheritance (spec 10 section 6.16, FR-FMT-073).</summary>
/// <param name="Fill">The fill over the page; no fill when the page declares that it has no background.</param>
/// <param name="Effects">The effects of the background; an empty list when it has none.</param>
/// <param name="Source">The page whose background this is: the page itself, its layout or its master.</param>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record EffectiveBackground(EffectiveValue<Fill> Fill, EffectiveValue<EffectProperties> Effects, SlideBase Source);
