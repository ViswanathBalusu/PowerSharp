// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>The line of a shape after inheritance (spec 10 section 6.2, FR-FMT-202): every property from the first level that declares it.</summary>
/// <param name="IsVisible">Whether the line is drawn: its effective fill is not no fill (FR-FMT-099).</param>
/// <param name="Width">The width.</param>
/// <param name="Cap">The cap.</param>
/// <param name="Compound">The compound type.</param>
/// <param name="Alignment">The pen alignment.</param>
/// <param name="Fill">The fill of the line.</param>
/// <param name="Dash">The dash pattern.</param>
/// <param name="Join">The join.</param>
/// <param name="Head">The head end, with its width and length.</param>
/// <param name="Tail">The tail end, with its width and length.</param>
/// <param name="Sketch">The sketch style, or <see langword="null"/>.</param>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record EffectiveLine(
    bool IsVisible,
    EffectiveValue<Length> Width,
    EffectiveValue<LineCap> Cap,
    EffectiveValue<CompoundLine> Compound,
    EffectiveValue<PenAlignment> Alignment,
    EffectiveValue<Fill> Fill,
    EffectiveValue<LineDash> Dash,
    EffectiveValue<LineJoin> Join,
    EffectiveValue<LineEnd> Head,
    EffectiveValue<LineEnd> Tail,
    EffectiveValue<LineSketch?> Sketch);
