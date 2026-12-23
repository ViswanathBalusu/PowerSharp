// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>
/// The formatting of a shape after inheritance (spec 10 sections 3.3 and 6.1, FR-FMT-200): an immutable snapshot. Colors that came from a style of the theme have
/// <c>phClr</c> replaced by the color of the style reference; no color is resolved to RGB, so resolve them with the effective theme of the page that is drawn.
/// </summary>
/// <param name="Fill">The fill, as one unit.</param>
/// <param name="Line">The line, property by property.</param>
/// <param name="Effects">The effects, as one unit; an empty list when no level declares any.</param>
/// <param name="Scene3D">The 3D scene, or <see langword="null"/>.</param>
/// <param name="Shape3D">The 3D format of the shape, or <see langword="null"/>.</param>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record EffectiveShapeFormat(
    EffectiveValue<Fill> Fill,
    EffectiveLine Line,
    EffectiveValue<EffectProperties> Effects,
    EffectiveValue<Scene3D?> Scene3D,
    EffectiveValue<Shape3D?> Shape3D);
