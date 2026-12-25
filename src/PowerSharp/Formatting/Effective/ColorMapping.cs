// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>Applies a function to every color of a fill, a line, an effect list or an image effect. An effect graph keeps its colors.</summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class ColorMapping
{
    internal static Fill Map(Fill fill, Func<ColorSpec, ColorSpec> map)
    {
        return fill switch
        {
            SolidFill solid => new SolidFill(map(solid.Color)),
            GradientFill gradient => new GradientFill(
                gradient.Stops.Select(stop => new GradientStop(stop.Position, map(stop.Color))).ToArray(),
                gradient.Shading,
                gradient.TileRect,
                gradient.Flip,
                gradient.RotateWithShape),
            PatternFill pattern => pattern with
            {
                Foreground = pattern.Foreground is { } foreground ? map(foreground) : null,
                Background = pattern.Background is { } background ? map(background) : null,
            },
            PictureFill picture when picture.Blip.Effects.Count > 0 =>
                picture with { Blip = picture.Blip with { Effects = picture.Blip.Effects.Select(effect => Map(effect, map)).ToArray() } },
            _ => fill,
        };
    }

    internal static LineProperties Map(LineProperties line, Func<ColorSpec, ColorSpec> map)
    {
        return line.Fill is not { } fill
            ? line
            : new LineProperties(line.Width, line.Cap, line.Compound, line.Alignment, Map(fill, map), line.Dash, line.Join, line.Head, line.Tail, line.Sketch);
    }

    internal static EffectProperties Map(EffectProperties effects, Func<ColorSpec, ColorSpec> map)
    {
        return effects is not EffectList list
            ? effects
            : list with
            {
                FillOverlay = list.FillOverlay is { } overlay ? overlay with { Fill = Map(overlay.Fill, map) } : null,
                Glow = list.Glow is { } glow ? glow with { Color = map(glow.Color) } : null,
                InnerShadow = list.InnerShadow is { } inner ? inner with { Color = map(inner.Color) } : null,
                OuterShadow = list.OuterShadow is { } outer ? outer with { Color = map(outer.Color) } : null,
                PresetShadow = list.PresetShadow is { } preset ? preset with { Color = map(preset.Color) } : null,
            };
    }

    private static ImageEffect Map(ImageEffect effect, Func<ColorSpec, ColorSpec> map)
    {
        return effect switch
        {
            DuotoneEffect duotone => new DuotoneEffect(map(duotone.Color1), map(duotone.Color2)),
            ColorChangeEffect change => change with { From = map(change.From), To = map(change.To) },
            ColorReplaceEffect replace => replace with { Color = map(replace.Color) },
            FillOverlayImageEffect overlay => overlay with { Fill = Map(overlay.Fill, map) },
            _ => effect,
        };
    }
}
