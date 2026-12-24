// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// The colors of the values of a region map (T17.21.05, FR-CHR-140): from the color of the lowest stop to that of the highest, through that of the middle one when there are three. Without colors in the file they
/// go from a light tone of the color of the series to the color itself.
/// </summary>
internal sealed class RegionMapColors
{
    private readonly EffectiveTheme? _theme;
    private readonly (double Place, ColorSpec Color)[] _stops;
    private readonly (double Lowest, double Highest) _range;
    private readonly bool _isDeclared;

    /// <summary>Makes the scale.</summary>
    /// <param name="scale">The colors of the file, or <see langword="null"/>.</param>
    /// <param name="usual">The color of the series.</param>
    /// <param name="theme">The theme, or <see langword="null"/>, which leaves only the colors of the stops.</param>
    /// <param name="values">The values; NaN is none.</param>
    internal RegionMapColors(ValueColorScale? scale, ColorSpec usual, EffectiveTheme? theme, ReadOnlySpan<double> values)
    {
        ArgumentNullException.ThrowIfNull(usual);
        _theme = theme;
        (double lowest, double highest) = (double.PositiveInfinity, double.NegativeInfinity);
        foreach (double value in values)
        {
            (lowest, highest) = double.IsNaN(value) ? (lowest, highest) : (Math.Min(lowest, value), Math.Max(highest, value));
        }

        _range = lowest <= highest ? (lowest, highest) : (0, 0);
        _isDeclared = scale is not null;
        if (scale is null)
        {
            _stops = [(_range.Lowest, usual.AddTransform(ColorTransform.Tint(Ratio.FromPercent(20)))), (_range.Highest, usual)];
            return;
        }

        double first = Place(scale.MinPosition, _range.Lowest);
        double last = Math.Max(first, Place(scale.MaxPosition, _range.Highest));
        _stops = scale.Mid is { } middle
            ? [(first, scale.Min), (Math.Clamp(scale.MidPosition is { } position ? Place(position, (first + last) / 2) : (first + last) / 2, first, last), middle), (last, scale.Max)]
            : [(first, scale.Min), (last, scale.Max)];

        double Place(ColorScalePosition position, double extreme)
        {
            double place = position.Kind switch
            {
                ColorScalePositionKind.Number => position.Value,
                ColorScalePositionKind.Percent => _range.Lowest + (position.Value / 100 * (_range.Highest - _range.Lowest)),
                _ => extreme,
            };
            return double.IsFinite(place) ? place : extreme;
        }
    }

    /// <summary>Gets the color of a value; those beyond the ends have the color of the end.</summary>
    internal ColorSpec GetColor(double value)
    {
        // With only one value, the map has the color of the highest stop.
        int next = Array.FindIndex(_stops, stop => value < stop.Place);
        if (next < 0)
        {
            return _stops[^1].Color;
        }

        if (next == 0)
        {
            return _stops[0].Color;
        }

        (double start, ColorSpec from) = _stops[next - 1];
        (double end, ColorSpec to) = _stops[next];
        double share = (value - start) / (end - start);
        if (share <= 0 || _theme is null)
        {
            return share < 0.5 ? from : to;
        }

        (ColorF a, ColorF b) = (_theme.Resolve(from), _theme.Resolve(to));
        return ColorSpec.FromSrgb(Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B)).WithAlpha(Ratio.FromFraction(a.A + ((b.A - a.A) * share)));

        byte Mix(float low, float high)
        {
            return (byte)Math.Clamp(Math.Round((low + ((high - low) * share)) * 255), 0, 255);
        }
    }

    /// <summary>Gets the key of the legend: the colors from the lowest value to the highest.</summary>
    internal GradientFill GetGradient()
    {
        double length = _range.Highest - _range.Lowest;
        if (!_isDeclared || !(length > 0))
        {
            return Fill.LinearGradient(Angle.Zero, new GradientStop(Ratio.Zero, _stops[0].Color), new GradientStop(Ratio.One, _stops[^1].Color));
        }

        IEnumerable<double> places = _stops.Select(static stop => stop.Place).Where(place => place > _range.Lowest && place < _range.Highest).Prepend(_range.Lowest).Append(_range.Highest).Distinct();
        return Fill.LinearGradient(Angle.Zero, [.. places.Select(place => new GradientStop(Ratio.FromFraction((place - _range.Lowest) / length), GetColor(place)))]);
    }
}
