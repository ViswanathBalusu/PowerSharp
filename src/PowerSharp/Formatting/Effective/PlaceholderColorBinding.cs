// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Formatting;

/// <summary>
/// Puts the color of a style reference in place of <c>phClr</c> in a style of the theme, keeping the transforms of both: those of the reference first. An effect
/// graph keeps its colors.
/// </summary>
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
        if (reference is null)
        {
            return fill;
        }

        return fill switch
        {
            SolidFill solid => new SolidFill(Bind(solid.Color, reference)),
            GradientFill gradient => new GradientFill(
                gradient.Stops.Select(stop => new GradientStop(stop.Position, Bind(stop.Color, reference))).ToArray(),
                gradient.Shading,
                gradient.TileRect,
                gradient.Flip,
                gradient.RotateWithShape),
            PatternFill pattern => pattern with
            {
                Foreground = pattern.Foreground is { } foreground ? Bind(foreground, reference) : null,
                Background = pattern.Background is { } background ? Bind(background, reference) : null,
            },
            PictureFill picture when picture.Blip.Effects.Count > 0 =>
                picture with { Blip = picture.Blip with { Effects = picture.Blip.Effects.Select(effect => Bind(effect, reference)).ToArray() } },
            _ => fill,
        };
    }

    internal static LineProperties Bind(LineProperties line, ColorSpec? reference)
    {
        return reference is null || line.Fill is not { } fill
            ? line
            : new LineProperties(line.Width, line.Cap, line.Compound, line.Alignment, Bind(fill, reference), line.Dash, line.Join, line.Head, line.Tail, line.Sketch);
    }

    internal static EffectStyle Bind(EffectStyle style, ColorSpec? reference)
    {
        if (reference is null)
        {
            return style;
        }

        EffectProperties? effects = style.Effects is EffectList list ? Bind(list, reference) : style.Effects;
        Shape3D? shape = style.Shape3D is { } format
            ? format with
            {
                ExtrusionColor = format.ExtrusionColor is { } extrusion ? Bind(extrusion, reference) : null,
                ContourColor = format.ContourColor is { } contour ? Bind(contour, reference) : null,
            }
            : null;
        return new EffectStyle(effects, style.Scene, shape);
    }

    private static EffectList Bind(EffectList list, ColorSpec reference)
    {
        return list with
        {
            FillOverlay = list.FillOverlay is { } overlay ? overlay with { Fill = Bind(overlay.Fill, reference) } : null,
            Glow = list.Glow is { } glow ? glow with { Color = Bind(glow.Color, reference) } : null,
            InnerShadow = list.InnerShadow is { } inner ? inner with { Color = Bind(inner.Color, reference) } : null,
            OuterShadow = list.OuterShadow is { } outer ? outer with { Color = Bind(outer.Color, reference) } : null,
            PresetShadow = list.PresetShadow is { } preset ? preset with { Color = Bind(preset.Color, reference) } : null,
        };
    }

    private static ImageEffect Bind(ImageEffect effect, ColorSpec reference)
    {
        return effect switch
        {
            DuotoneEffect duotone => new DuotoneEffect(Bind(duotone.Color1, reference), Bind(duotone.Color2, reference)),
            ColorChangeEffect change => change with { From = Bind(change.From, reference), To = Bind(change.To, reference) },
            ColorReplaceEffect replace => replace with { Color = Bind(replace.Color, reference) },
            FillOverlayImageEffect overlay => overlay with { Fill = Bind(overlay.Fill, reference) },
            _ => effect,
        };
    }
}
