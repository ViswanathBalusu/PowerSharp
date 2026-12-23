// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

/// <summary>
/// Compares lines by what they look like, not by how they are declared (FR-FMT-102): two outlines that are written differently, one stating a value that the other leaves to
/// the built-in default, are equivalent when a renderer draws them the same.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is compared.</b> Both lines are first completed with the built-in defaults of FR-FMT-098 (<see cref="LineDefaults.Resolve"/>), so a declared default equals an omitted one:
/// a width of 9,525 EMU equals no width, a flat cap equals no cap, a solid dash equals no dash, and so on. The comparison is of the lines as given: the caller resolves the levels
/// of spec 10 section 6.1 (declared, placeholder, style reference) first, as a line that inherits a value from a level has not declared it and the default is not what is drawn.
/// </para>
/// <para>
/// <b>Invisible lines.</b> A line is drawn only when its effective fill is not no fill (FR-FMT-099). Two lines that are not drawn look alike whatever else they declare, so they are
/// equivalent; an invisible line and a visible one are not. A gradient without stops has no effective fill and one with a single stop is the solid fill of that stop (spec 10
/// section 6.7).
/// </para>
/// <para>
/// <b>Fills.</b> Colors are compared after resolution with <see cref="ColorResolver"/> in the given context, so the scheme color <c>accent1</c> equals the sRGB color that the theme
/// gives it, and bit-identical resolved values are the only equal ones. Gradient stops are compared in position order (a stable sort, as the renderer sorts them); a missing shading is
/// linear at 0 degrees unscaled, a missing <c>scaled</c> flag is false, a missing <c>rotWithShape</c> flag is true and a missing tile rectangle is the zero rectangle (FR-FMT-025 to
/// FR-FMT-027). A pattern fill takes the black and white of FR-FMT-042 for a missing color, and a pattern that is missing or unknown renders as its background color alone
/// (FR-FMT-044), so its foreground is not compared.
/// </para>
/// <para>
/// <b>Dashes.</b> A dash is compared as its pattern in multiples of the line width: a preset gives the array of <see cref="PresetDashTable"/> and a custom dash its stops, both reduced
/// to the shortest period, so a custom dash of 4 and 3 equals the preset <see cref="PresetLineDash.Dash"/> and a repeated pattern equals the single one. A solid preset, an unknown
/// preset and no dash all have an empty pattern.
/// </para>
/// <para>
/// <b>Joins and ends.</b> A miter join without a limit has the limit of 8 (<see cref="LineDefaults.MiterLimit"/>). An end of type none draws nothing, so its width and length are not
/// compared; for the other types a missing width or length is medium.
/// </para>
/// <para>
/// <b>Sketches.</b> A missing sketch and a sketch of type <see cref="LineSketchType.None"/> draw the same, whatever the seed of the latter. Two real sketches are equivalent when their
/// types and seeds are equal: the seed decides the noise, so a missing seed is not the same as a declared one.
/// </para>
/// <para>
/// The comparison errs on the side of "not equivalent": it never joins two lines that a renderer draws differently, but it may keep apart two that happen to look alike, for example
/// a custom dash and a preset whose patterns differ by a rounding of 1 unit.
/// </para>
/// </remarks>
public static class LineEquivalence
{
    private const int UnitsPerWhole = Ratio.UnitsPerWhole;

    /// <summary>Tells whether two lines have the same effective appearance after the built-in defaults are applied (FR-FMT-102).</summary>
    /// <param name="line">The first line, or <see langword="null"/> for a line that declares nothing.</param>
    /// <param name="other">The line to compare with, or <see langword="null"/> for a line that declares nothing.</param>
    /// <param name="context">The context that resolves the scheme colors and the system colors of the fills, normally that of the shape that owns both lines.</param>
    /// <returns>
    /// <see langword="true"/> when both lines are drawn the same, or neither is drawn; <see langword="false"/> when any resolved width, cap, compound type, pen alignment, fill, dash, join,
    /// line end or sketch differs.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static bool IsEquivalentTo(this LineProperties? line, LineProperties? other, IColorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        LineProperties first = LineDefaults.Resolve(line);
        LineProperties second = LineDefaults.Resolve(other);
        Fill? firstFill = Effective(first.Fill);
        Fill? secondFill = Effective(second.Fill);
        if (firstFill is null || secondFill is null)
        {
            // FR-FMT-099: a line without an effective fill is not drawn, and nothing else of it shows.
            return firstFill is null && secondFill is null;
        }

        return first.Width == second.Width
            && first.Cap == second.Cap
            && first.Compound == second.Compound
            && first.Alignment == second.Alignment
            && FillsEqual(firstFill, secondFill, context)
            && DashesEqual(first.Dash!, second.Dash!)
            && JoinsEqual(first.Join!, second.Join!)
            && EndsEqual(first.Head!, second.Head!)
            && EndsEqual(first.Tail!, second.Tail!)
            && SketchesEqual(first.Sketch, second.Sketch);
    }

    // ---- fills ------------------------------------------------------------------------------------------------------------------------------

    // The fill that is drawn: null for no fill and for a gradient without stops, the solid fill of the stop for a gradient with one (spec 10 section 6.7).
    private static Fill? Effective(Fill? fill)
    {
        switch (fill)
        {
            case null or NoFill:
                return null;
            case GradientFill { Stops.Count: 0 }:
                return null;
            case GradientFill { Stops.Count: 1 } single:
                return new SolidFill(single.Stops[0].Color);
            default:
                return fill;
        }
    }

    private static bool FillsEqual(Fill first, Fill second, IColorContext context)
    {
        switch (first)
        {
            case SolidFill solid when second is SolidFill otherSolid:
                return Resolve(solid.Color, context) == Resolve(otherSolid.Color, context);
            case GradientFill gradient when second is GradientFill otherGradient:
                return GradientsEqual(gradient, otherGradient, context);
            case PatternFill pattern when second is PatternFill otherPattern:
                return PatternsEqual(pattern, otherPattern, context);
            case SolidFill or GradientFill or PatternFill:
                return false;
            default:
                // A kind that a line does not allow: the records compare themselves.
                return first.Equals(second);
        }
    }

    private static ColorF Resolve(ColorSpec color, IColorContext context)
    {
        return ColorResolver.Resolve(color, context);
    }

    private static bool GradientsEqual(GradientFill first, GradientFill second, IColorContext context)
    {
        if (first.Stops.Count != second.Stops.Count
            || (first.RotateWithShape ?? true) != (second.RotateWithShape ?? true)
            || first.Flip != second.Flip
            || (first.TileRect ?? RelativeRect.None) != (second.TileRect ?? RelativeRect.None)
            || !ShadingsEqual(first.Shading, second.Shading))
        {
            return false;
        }

        GradientStop[] firstStops = SortedStops(first);
        GradientStop[] secondStops = SortedStops(second);
        for (int i = 0; i < firstStops.Length; i++)
        {
            if (firstStops[i].Position != secondStops[i].Position
                || Resolve(firstStops[i].Color, context) != Resolve(secondStops[i].Color, context))
            {
                return false;
            }
        }

        return true;
    }

    // A stable sort by position: stops at one position keep their document order (spec 10 section 6.7).
    private static GradientStop[] SortedStops(GradientFill gradient)
    {
        var stops = new GradientStop[gradient.Stops.Count];
        for (int i = 0; i < stops.Length; i++)
        {
            GradientStop stop = gradient.Stops[i];
            int j = i;
            while (j > 0 && stops[j - 1].Position.Units > stop.Position.Units)
            {
                stops[j] = stops[j - 1];
                j--;
            }

            stops[j] = stop;
        }

        return stops;
    }

    private static bool ShadingsEqual(GradientShading? first, GradientShading? second)
    {
        // No shading is linear at 0 degrees, unscaled (FR-FMT-027); a missing scaled flag is false (FR-FMT-026).
        first ??= new LinearShading(Angle.Zero, null);
        second ??= new LinearShading(Angle.Zero, null);
        if (first is LinearShading linear && second is LinearShading otherLinear)
        {
            return linear.Angle == otherLinear.Angle && (linear.Scaled ?? false) == (otherLinear.Scaled ?? false);
        }

        return first.Equals(second);
    }

    private static bool PatternsEqual(PatternFill first, PatternFill second, IColorContext context)
    {
        // A missing color is black for the foreground and white for the background (FR-FMT-042).
        ColorF firstBackground = Resolve(first.Background ?? ColorSpec.FromSrgb(255, 255, 255), context);
        ColorF secondBackground = Resolve(second.Background ?? ColorSpec.FromSrgb(255, 255, 255), context);
        if (firstBackground != secondBackground)
        {
            return false;
        }

        bool firstDrawn = IsDrawnPattern(first);
        bool secondDrawn = IsDrawnPattern(second);
        if (!firstDrawn || !secondDrawn)
        {
            // A pattern that is missing or unknown renders as its background alone (FR-FMT-044).
            return firstDrawn == secondDrawn;
        }

        return first.Pattern == second.Pattern
            && Resolve(first.Foreground ?? ColorSpec.FromSrgb(0, 0, 0), context) == Resolve(second.Foreground ?? ColorSpec.FromSrgb(0, 0, 0), context);
    }

    private static bool IsDrawnPattern(PatternFill pattern)
    {
        return pattern.Pattern is { } preset && preset != PresetPattern.Unknown;
    }

    // ---- dashes -----------------------------------------------------------------------------------------------------------------------------

    private static bool DashesEqual(LineDash first, LineDash second)
    {
        return Pattern(first).AsSpan().SequenceEqual(Pattern(second));
    }

    // The dash pattern in units of 1/100,000 of the line width, alternating drawn and blank runs, reduced to its shortest period; empty for a continuous line.
    private static int[] Pattern(LineDash dash)
    {
        int[] runs;
        if (dash is CustomDash custom)
        {
            runs = new int[custom.Stops.Count * 2];
            for (int i = 0; i < custom.Stops.Count; i++)
            {
                runs[2 * i] = custom.Stops[i].Dash.Units;
                runs[(2 * i) + 1] = custom.Stops[i].Space.Units;
            }
        }
        else
        {
            ReadOnlySpan<int> array = PresetDashTable.GetDashArray(((PresetDash)dash).Value);
            runs = new int[array.Length];
            for (int i = 0; i < runs.Length; i++)
            {
                runs[i] = array[i] * UnitsPerWhole;
            }
        }

        return ShortestPeriod(runs);
    }

    private static int[] ShortestPeriod(int[] runs)
    {
        int pairs = runs.Length / 2;
        for (int period = 1; period < pairs; period++)
        {
            if (pairs % period != 0)
            {
                continue;
            }

            int length = period * 2;
            bool repeats = true;
            for (int i = length; i < runs.Length && repeats; i++)
            {
                repeats = runs[i] == runs[i % length];
            }

            if (repeats)
            {
                return runs[..length];
            }
        }

        return runs;
    }

    // ---- sketches ----------------------------------------------------------------------------------------------------------------------------

    private static bool SketchesEqual(LineSketch? first, LineSketch? second)
    {
        // No sketch and a sketch of type none are the same line (the element lineSketchNone is equivalent to an empty type, [MS-ODRAWXML] 2.38.3.3).
        bool firstDrawn = first is { Type: not LineSketchType.None };
        bool secondDrawn = second is { Type: not LineSketchType.None };
        if (!firstDrawn && !secondDrawn)
        {
            return true;
        }

        return firstDrawn && secondDrawn && first == second;
    }

    // ---- joins and ends ---------------------------------------------------------------------------------------------------------------------

    private static bool JoinsEqual(LineJoin first, LineJoin second)
    {
        if (first is MiterJoin miter && second is MiterJoin otherMiter)
        {
            return LineDefaults.ResolveMiterLimit(miter) == LineDefaults.ResolveMiterLimit(otherMiter);
        }

        return first.Equals(second);
    }

    private static bool EndsEqual(LineEnd first, LineEnd second)
    {
        if (first.Type != second.Type)
        {
            return false;
        }

        // An end of type none draws nothing, whatever its size.
        return first.Type == LineEndType.None
            || ((first.Width ?? LineDefaults.EndWidth) == (second.Width ?? LineDefaults.EndWidth)
                && (first.Length ?? LineDefaults.EndLength) == (second.Length ?? LineDefaults.EndLength));
    }
}
