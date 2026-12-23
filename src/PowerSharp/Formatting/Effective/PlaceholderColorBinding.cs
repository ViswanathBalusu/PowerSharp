// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Formatting;

/// <summary>
/// Puts the color of a style reference in place of <c>phClr</c> in a style of the theme, keeping the transforms of both: those of the reference first. An effect
/// graph keeps its colors.
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class PlaceholderColorBinding
{
    internal static ColorSpec Bind(ColorSpec color, ColorSpec? reference)
    {
        if (reference is null || color.Kind != ColorKind.Scheme || color.Scheme != SchemeColor.PlaceholderColor)
        {
            return color;
        }

        return color.Transforms.Count == 0 ? reference : reference.WithTransforms(reference.Transforms.Concat(color.Transforms));
    }

    internal static Fill Bind(Fill fill, ColorSpec? reference)
    {
        return reference is null ? fill : ColorMapping.Map(fill, color => Bind(color, reference));
    }

    internal static LineProperties Bind(LineProperties line, ColorSpec? reference)
    {
        return reference is null ? line : ColorMapping.Map(line, color => Bind(color, reference));
    }

    internal static EffectStyle Bind(EffectStyle style, ColorSpec? reference)
    {
        if (reference is null)
        {
            return style;
        }

        EffectProperties? effects = style.Effects is { } declared ? ColorMapping.Map(declared, color => Bind(color, reference)) : null;
        Shape3D? shape = style.Shape3D is { } format
            ? format with
            {
                ExtrusionColor = format.ExtrusionColor is { } extrusion ? Bind(extrusion, reference) : null,
                ContourColor = format.ContourColor is { } contour ? Bind(contour, reference) : null,
            }
            : null;
        return new EffectStyle(effects, style.Scene, shape);
    }
}
