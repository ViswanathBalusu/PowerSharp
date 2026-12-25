// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formatting;

public sealed partial class ShapeFormat
{
    /// <summary>
    /// Writes the effective formatting of the shape as declared formatting (FR-FMT-225), so that it keeps its look when it is moved to a presentation with another theme: the "keep source formatting" of pasting.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A value that the shape declares stays as it is, so its theme colors remain theme colors (FR-FMT-226). A value that comes from a placeholder or the shape style is written with its colors resolved to
    /// literal sRGB colors. A value that nothing but the built-in default gives is not written, except a missing fill or line, which is written as none. The whole call is one mutation.
    /// </para>
    /// </remarks>
    public void Materialize()
    {
        if (Parent is not Shape shape || shape.FindAncestor<SlideBase>() is not { } page)
        {
            return;
        }

        EffectiveShapeFormat effective = shape.GetEffectiveFormat();
        EffectiveTheme theme = page.GetEffectiveTheme();
        ColorSpec Literal(ColorSpec color)
        {
            ColorF resolved = theme.Resolve(color);
            var literal = ColorSpec.FromSrgb(Channel(resolved.R), Channel(resolved.G), Channel(resolved.B));
            return resolved.A >= 1f ? literal : literal.WithAlpha(new Ratio((int)Math.Round(resolved.A * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero)));
        }

        using var batch = ChangeBatch.Begin(this);
        if (_fill is null && effective.Fill.Source != SourceLevel.Background)
        {
            Fill = Literalize(effective.Fill.Value, Literal);
        }

        Line = MaterialLine(effective.Line, Literal);
        if (_effects is null && effective.Effects.Value is EffectList list && (effective.Effects.Source != SourceLevel.BuiltInDefault || !list.IsEmpty))
        {
            Effects = Literalize(list, Literal);
        }

        Scene3D ??= effective.Scene3D.Value;
        if (_shape3D is null && effective.Shape3D.Value is { } solid)
        {
            Shape3D = solid with
            {
                ExtrusionColor = solid.ExtrusionColor is { } extrusion ? Literal(extrusion) : null,
                ContourColor = solid.ContourColor is { } contour ? Literal(contour) : null,
            };
        }
    }

    private static byte Channel(float value)
    {
        return (byte)Math.Round(Math.Clamp(value, 0f, 1f) * 255.0, MidpointRounding.AwayFromZero);
    }

    private static Fill Literalize(Fill fill, Func<ColorSpec, ColorSpec> literal)
    {
        return fill switch
        {
            SolidFill solid => solid with { Color = literal(solid.Color) },
            GradientFill gradient => gradient with { Stops = [.. gradient.Stops.Select(stop => stop with { Color = literal(stop.Color) })] },
            PatternFill pattern => pattern with
            {
                Foreground = pattern.Foreground is { } foreground ? literal(foreground) : null,
                Background = pattern.Background is { } background ? literal(background) : null,
            },
            _ => fill,
        };
    }

    private static EffectList Literalize(EffectList list, Func<ColorSpec, ColorSpec> literal)
    {
        return list with
        {
            Glow = list.Glow is { } glow ? glow with { Color = literal(glow.Color) } : null,
            InnerShadow = list.InnerShadow is { } inner ? inner with { Color = literal(inner.Color) } : null,
            OuterShadow = list.OuterShadow is { } outer ? outer with { Color = literal(outer.Color) } : null,
            PresetShadow = list.PresetShadow is { } preset ? preset with { Color = literal(preset.Color) } : null,
            FillOverlay = list.FillOverlay is { } overlay ? overlay with { Fill = Literalize(overlay.Fill, literal) } : null,
        };
    }

    private LineProperties MaterialLine(EffectiveLine line, Func<ColorSpec, ColorSpec> literal)
    {
        LineProperties own = _line ?? new LineProperties();
        if (!line.IsVisible)
        {
            return own with { Fill = own.Fill ?? Formatting.Fill.None };
        }

        static T? Given<T>(EffectiveValue<T> value)
        {
            return value.Source == SourceLevel.BuiltInDefault ? default : value.Value;
        }

        static T? Value<T>(EffectiveValue<T> value)
            where T : struct
        {
            return value.Source == SourceLevel.BuiltInDefault ? null : value.Value;
        }

        return own with
        {
            Fill = own.Fill ?? Literalize(line.Fill.Value, literal),
            Width = own.Width ?? Value(line.Width),
            Cap = own.Cap ?? Value(line.Cap),
            Compound = own.Compound ?? Value(line.Compound),
            Alignment = own.Alignment ?? Value(line.Alignment),
            Dash = own.Dash ?? Given(line.Dash),
            Join = own.Join ?? Given(line.Join),
            Head = own.Head ?? Given(line.Head),
            Tail = own.Tail ?? Given(line.Tail),
            Sketch = own.Sketch ?? Given(line.Sketch),
        };
    }
}
