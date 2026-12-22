// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// CIEDE2000 palette snapping (spec 40 §6, FR-ENH-103): a literal color within the kit's tolerance of a palette color becomes that
/// palette color, so a theme slot of the palette is written as a theme color. Farther colors and theme colors stay.
/// </summary>
internal sealed class ColorSnapper(BrandKit kit, EffectiveTheme theme)
{
    private readonly ColorF[] _palette = [.. kit.Palette.Select(theme.Resolve)];

    // The nearest palette color and how far it is.
    internal (int Index, double DeltaE) Nearest(ColorF color)
    {
        (int Index, double DeltaE) nearest = (0, double.PositiveInfinity);
        for (int i = 0; i < _palette.Length; i++)
        {
            double distance = ColorMetrics.DeltaE2000(color, _palette[i]);
            if (distance < nearest.DeltaE)
            {
                nearest = (i, distance);
            }
        }

        return nearest;
    }

    internal ColorF Palette(int index)
    {
        return _palette[index];
    }

    // The fill with its colors snapped, or null when no color changes.
    internal Fill? Snap(Fill? fill)
    {
        if (_palette.Length == 0)
        {
            return null;
        }

        switch (fill)
        {
            case SolidFill solid:
                return Snapped(solid.Color) is { } color ? new SolidFill(color) : null;
            case GradientFill gradient:
                GradientStop[] stops = [.. gradient.Stops];
                bool changed = false;
                for (int i = 0; i < stops.Length; i++)
                {
                    if (Snapped(stops[i].Color) is { } stopColor)
                    {
                        stops[i] = new GradientStop(stops[i].Position, stopColor);
                        changed = true;
                    }
                }

                return changed ? gradient with { Stops = stops } : null;
            case PatternFill pattern:
                ColorSpec? foreground = pattern.Foreground is { } f ? Snapped(f) : null;
                ColorSpec? background = pattern.Background is { } b ? Snapped(b) : null;
                return foreground is null && background is null
                    ? null
                    : pattern with { Foreground = foreground ?? pattern.Foreground, Background = background ?? pattern.Background };
            default:
                return null;
        }
    }

    // The palette color in place of a literal color, keeping its transparency; null when it stays.
    private ColorSpec? Snapped(ColorSpec color)
    {
        if (color.Kind == ColorKind.Scheme)
        {
            return null;
        }

        (int index, double deltaE) = Nearest(theme.Resolve(color));
        if (deltaE > kit.ColorTolerance)
        {
            return null;
        }

        ColorSpec target = kit.Palette[index];
        ColorTransform[] alpha = [.. color.Transforms.Where(static t => t.Kind is ColorTransformKind.Alpha or ColorTransformKind.AlphaModulation or ColorTransformKind.AlphaOffset)];
        if (alpha.Length > 0)
        {
            target = target.WithTransforms([.. target.Transforms, .. alpha]);
        }

        return target.Equals(color) ? null : target;
    }
}
