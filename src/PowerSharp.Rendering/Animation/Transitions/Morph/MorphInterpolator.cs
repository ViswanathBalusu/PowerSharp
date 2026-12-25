// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Animation;

/// <summary>Finds the formatting between those of two matched shapes (FR-ANI-571).</summary>
internal static class MorphInterpolator
{
    // Measured: the speed grows evenly in the first quarter of the time and falls evenly to 0 in the rest.
    private const double Start = 0.25;

    /// <summary>Gets the eased progress of a morph.</summary>
    internal static double Ease(double progress)
    {
        double p = Math.Clamp(progress, 0, 1);
        return p < Start ? p * p / Start : 1 - ((1 - p) * (1 - p) / (1 - Start));
    }

    /// <summary>Gets the opacity of something without a partner that leaves. It is gone after a third of the way.</summary>
    internal static double Leave(double s)
    {
        return Math.Clamp(1 - (3 * s), 0, 1);
    }

    /// <summary>Gets the opacity of something without a partner that comes. It is seen from two thirds of the way on.</summary>
    internal static double Come(double s)
    {
        return Math.Clamp((3 * s) - 2, 0, 1);
    }

    /// <summary>Gets the formatting at a part of the way: solid colors by channel of sRGB, their opacity and the width of the line.</summary>
    /// <param name="from">The formatting of the shape that leaves.</param>
    /// <param name="fromTheme">The theme that its colors are resolved with.</param>
    /// <param name="to">The formatting of the shape that comes.</param>
    /// <param name="toTheme">Its theme.</param>
    /// <param name="s">The eased progress.</param>
    /// <returns>The formatting, or <see langword="null"/> when something differs that has no values in between, so that the two looks are cross-faded.</returns>
    internal static EffectiveShapeFormat? Mix(EffectiveShapeFormat from, EffectiveTheme fromTheme, EffectiveShapeFormat to, EffectiveTheme toTheme, double s)
    {
        if (!Equals(from.Effects.Value, to.Effects.Value) || !Equals(from.Scene3D.Value, to.Scene3D.Value) || !Equals(from.Shape3D.Value, to.Shape3D.Value)
            || Mix(from.Fill.Value, fromTheme, to.Fill.Value, toTheme, s) is not { } fill
            || Mix(from.Line, fromTheme, to.Line, toTheme, s) is not { } line)
        {
            return null;
        }

        return to with { Fill = Declared(fill), Line = line };
    }

    private static EffectiveLine? Mix(EffectiveLine from, EffectiveTheme fromTheme, EffectiveLine to, EffectiveTheme toTheme, double s)
    {
        if (!from.IsVisible && !to.IsVisible)
        {
            return to;
        }

        // A line that only one of the shapes has fades and keeps its style.
        EffectiveLine style = to.IsVisible ? to : from;
        if (from.IsVisible && to.IsVisible
            && !(Equals(from.Cap.Value, to.Cap.Value) && Equals(from.Compound.Value, to.Compound.Value) && Equals(from.Alignment.Value, to.Alignment.Value) && Equals(from.Dash.Value, to.Dash.Value)
                && Equals(from.Join.Value, to.Join.Value) && Equals(from.Head.Value, to.Head.Value) && Equals(from.Tail.Value, to.Tail.Value) && Equals(from.Sketch.Value, to.Sketch.Value)))
        {
            return null;
        }

        if (Mix(from.IsVisible ? from.Fill.Value : Fill.None, fromTheme, to.IsVisible ? to.Fill.Value : Fill.None, toTheme, s) is not { } fill)
        {
            return null;
        }

        double width = MorphBox.Mix((from.IsVisible ? from : to).Width.Value.ToPoints(), (to.IsVisible ? to : from).Width.Value.ToPoints(), s);
        return style with { Fill = Declared(fill), Width = Declared(Length.FromPoints(width)) };
    }

    private static Fill? Mix(Fill from, EffectiveTheme fromTheme, Fill to, EffectiveTheme toTheme, double s)
    {
        if ((from is NoFill && to is NoFill) || (from is PictureFill && from.Equals(to)))
        {
            return to;
        }

        if (from is not (SolidFill or NoFill) || to is not (SolidFill or NoFill))
        {
            return null;
        }

        ColorF? start = from is SolidFill first ? SolidPaintMapper.Map(first.Color, fromTheme).Color : null;
        ColorF? end = to is SolidFill second ? SolidPaintMapper.Map(second.Color, toTheme).Color : null;

        // No fill is one of the other color that is not seen.
        ColorF a = start ?? (end!.Value with { A = 0 });
        ColorF b = end ?? (start!.Value with { A = 0 });
        var mixed = ColorSpec.FromSrgb(Channel(a.R, b.R), Channel(a.G, b.G), Channel(a.B, b.B));
        double alpha = MorphBox.Mix(a.A, b.A, s);
        return new SolidFill(alpha < 1 ? mixed.WithAlpha(Ratio.FromFraction(alpha)) : mixed);

        byte Channel(float x, float y)
        {
            return (byte)Math.Clamp(Math.Round(byte.MaxValue * MorphBox.Mix(x, y, s)), 0, byte.MaxValue);
        }
    }

    private static EffectiveValue<T> Declared<T>(T value)
    {
        return new EffectiveValue<T>(value, SourceLevel.Declared, null);
    }
}
