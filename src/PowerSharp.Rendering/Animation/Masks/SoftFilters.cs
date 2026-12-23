// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Animation;
using PowerSharp.Animation.Formulas;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Animation;

/// <summary>
/// The masks of animation filters whose front is soft. The alpha at a point is <c>((1 + e) q - d) / e</c>, cut to 0 and 1: d is the normalized distance of the point from where the filter starts and e the width of the front, 1/7 of the way for every
/// filter. An exit takes away what an entrance brings, or plays it backwards for blinds, checkerboard and strips. The distances and the width were read from the frames of videos that PowerPoint 16.0 (build 20625) exported, with an error of about 0.015 in alpha.
/// </summary>
internal static class SoftFilters
{
    /// <summary>The width of the front as a part of the way.</summary>
    internal const double Front = 1 / 7.0;

    internal const int Cells = 6;
    internal const int StripSteps = 16;

    /// <summary>The width of a random bar in points. In a video of 640 pixels it is one of them.</summary>
    internal const double BarWidth = 1.5;

    private const int MaxBars = 640;

    // The mask reaches over the edges of the target, so that it does not blend them a second time.
    private const float Margin = 4;

    /// <summary>Tells whether a filter has a soft front.</summary>
    internal static bool IsSoft(FilterKind kind)
    {
        return kind is FilterKind.Barn or FilterKind.Blinds or FilterKind.Box or FilterKind.Checkerboard or FilterKind.Circle or FilterKind.Diamond or FilterKind.Plus or FilterKind.Strips or FilterKind.Wedge or FilterKind.Wheel
            or FilterKind.Wipe;
    }

    /// <summary>Gets the alpha of what an entrance brings.</summary>
    /// <param name="distance">The normalized distance from the start of the filter.</param>
    /// <param name="q">The progress.</param>
    internal static double GetAlpha(double distance, double q)
    {
        return Math.Clamp((((1 + Front) * q) - distance) / Front, 0, 1);
    }

    /// <summary>Gets the mask of a filter without a soft front. The number of parts that appear at random does not grow evenly.</summary>
    internal static RevealMask GetRandomMask(FilterState filter, SizeF size)
    {
        if (filter.Kind is not (FilterKind.RandomBar or FilterKind.Dissolve or FilterKind.Pixelate))
        {
            return RevealMasks.Of(filter, size);
        }

        double shown = TransitionEasing.SmoothStep(Math.Clamp(filter.Progress, 0, 1));
        if (filter.Kind != FilterKind.RandomBar)
        {
            return RevealMasks.Of(filter with { Progress = TransitionEasing.SmoothStep(shown) }, size);
        }

        if (shown is <= 0 or >= 1)
        {
            return RevealMasks.Of(filter with { Progress = shown }, size);
        }

        bool isVertical = filter.Parameter is FilterParameter.Vertical;
        int count = (int)Math.Clamp(Math.Round((isVertical ? size.Width : size.Height) / BarWidth), 1, MaxBars);
        Path bars = RevealMasks.RandomBars(size, isVertical, new SeededRandom(unchecked((ulong)filter.Seed)), filter.IsOut ? 1 - shown : shown, count);
        return new RevealMask(filter.IsOut ? RevealMasks.Complement(bars, size) : bars, Matrix3x2.Identity, 1);
    }

    /// <summary>Gets how many masks a filter has, which are applied one after the other.</summary>
    internal static int CountMasks(FilterState filter)
    {
        return filter.Kind == FilterKind.Plus && (filter.Parameter is FilterParameter.In) != filter.IsOut ? 2 : 1;
    }

    /// <summary>Paints a mask of a filter, whose box has its corner at the origin.</summary>
    /// <param name="filter">The filter, for which <see cref="IsSoft"/> is <see langword="true"/>.</param>
    /// <param name="size">The size of the box.</param>
    /// <param name="mask">The sub-list to paint on.</param>
    /// <param name="index">The index of the mask.</param>
    internal static void Paint(FilterState filter, SizeF size, DisplayListBuilder mask, int index = 0)
    {
        double shown = Math.Clamp(filter.Progress, 0, 1);

        // Most exits take away in the direction in which the entrance brings; the exits with many parts play the entrance backwards.
        bool isComplement = filter.IsOut && filter.Kind is not (FilterKind.Blinds or FilterKind.Checkerboard or FilterKind.Strips);
        double q = isComplement ? 1 - shown : shown;
        FilterParameter? parameter = filter.Parameter;
        var ramp = new Ramp(q, IsReversed: parameter is FilterParameter.In, IsComplement: isComplement);
        float w = size.Width;
        float h = size.Height;
        switch (filter.Kind)
        {
            case FilterKind.Wipe:
                // The word names the edge where the wipe begins.
                (PointF from, PointF to) = parameter switch
                {
                    FilterParameter.Up => (default(PointF), new PointF(0, h)),
                    FilterParameter.Down => (new PointF(0, h), default),
                    FilterParameter.Right => (new PointF(w, 0), default),
                    _ => (default, new PointF(w, 0)),
                };
                Fill(mask, size, new LinearGradientPaint(from, to, ramp.GetStops()));
                break;
            case FilterKind.Barn:
                PointF end = parameter is FilterParameter.InVertical or FilterParameter.OutVertical ? new PointF(w, 0) : new PointF(0, h);
                Fill(mask, size, new LinearGradientPaint(default, end, (ramp with { IsReversed = parameter is FilterParameter.InHorizontal or FilterParameter.InVertical }).GetStops((0.5, 0), (0.5, 1))));
                break;
            case FilterKind.Blinds:
                bool isUpright = parameter is FilterParameter.Vertical;
                Fill(mask, size, new LinearGradientPaint(default, isUpright ? new PointF(w / Cells, 0) : new PointF(0, h / Cells), ramp.GetStops(), ExtendMode.Repeat));
                break;
            case FilterKind.Checkerboard:
                PaintChecker(mask, size, parameter is FilterParameter.Down, ramp);
                break;
            case FilterKind.Box:
                Fill(mask, size, new RectGradientPaint(default, new RectangleF(-1, -1, 2, 2), ramp.GetStops(), transform: Matrix3x2.CreateScale(w / 2, h / 2) * Matrix3x2.CreateTranslation(w / 2, h / 2)));
                break;
            case FilterKind.Circle:
                // The circle through the corners, stretched with the box.
                float reach = MathF.Sqrt(2) / 2;
                Fill(mask, size, new RadialGradientPaint(default, 0, default, 1, ramp.GetStops(), transform: Matrix3x2.CreateScale(w * reach, h * reach) * Matrix3x2.CreateTranslation(w / 2, h / 2)));
                break;
            case FilterKind.Diamond:
                // Both diagonal distances run from -1 to 1 in paint space, and the larger one is |x| / w + |y| / h.
                Fill(mask, size, new RectGradientPaint(default, new RectangleF(-1, -1, 2, 2), ramp.GetStops(), transform: new Matrix3x2(w / 2, h / 2, w / 2, -h / 2, w / 2, h / 2)));
                break;
            case FilterKind.Plus:
                PaintPlus(mask, size, q, isUnion: CountMasks(filter) == 1, filter, index);
                break;
            case FilterKind.Strips:
                PaintStrips(mask, size, parameter, ramp);
                break;
            case FilterKind.Wedge:
                PaintTurn(mask, size, ramp.GetStops((0, 0.5), (1, 0.5)));
                break;
            default:
                int spokes = Math.Clamp(filter.Spokes ?? 1, 1, PowerSharp.Transitions.WheelOptions.MaxSpokes);
                var sectors = new (double, double)[spokes];
                for (int i = 0; i < spokes; i++)
                {
                    sectors[i] = (i / (double)spokes, (i + 1) / (double)spokes);
                }

                PaintTurn(mask, size, ramp.GetStops(sectors));
                break;
        }
    }

    // Two bands that cross. What they cover is seen, or what they leave: then one mask takes away each band.
    private static void PaintPlus(DisplayListBuilder mask, SizeF size, double q, bool isUnion, FilterState filter, int index)
    {
        var ramp = new Ramp(filter.Parameter is FilterParameter.In ? 1 - q : q, IsReversed: false, IsComplement: !isUnion);
        GradientStops stops = ramp.GetStops((0.5, 0), (0.5, 1));
        if (isUnion || index == 0)
        {
            Fill(mask, size, new LinearGradientPaint(default, new PointF(size.Width, 0), stops));
        }

        if (isUnion || index == 1)
        {
            Fill(mask, size, new LinearGradientPaint(default, new PointF(0, size.Height), stops));
        }
    }

    // Every second row is moved by half a square.
    private static void PaintChecker(DisplayListBuilder mask, SizeF size, bool isDown, Ramp ramp)
    {
        float along = (isDown ? size.Height : size.Width) / Cells;
        GradientStops stops = ramp.GetStops();
        for (int parity = 0; parity < 2; parity++)
        {
            var rows = new PathBuilder();
            for (int row = parity; row < Cells; row += 2)
            {
                float across = isDown ? size.Width : size.Height;
                float start = row == 0 ? -Margin : across * row / Cells;
                float end = row == Cells - 1 ? across + Margin : across * (row + 1) / Cells;
                float length = (along * Cells) + Margin;
                TransitionFrame.AddPolygon(rows, isDown
                    ? [new(start, -Margin), new(end, -Margin), new(end, length), new(start, length)]
                    : [new(-Margin, start), new(length, start), new(length, end), new(-Margin, end)]);
            }

            float first = parity * along / 2;
            var paint = new LinearGradientPaint(isDown ? new PointF(0, first) : new PointF(first, 0), isDown ? new PointF(0, first + along) : new PointF(first + along, 0), stops, ExtendMode.Repeat);
            mask.FillPath(mask.AddPath(rows.ToPath()), mask.AddPaint(paint));
        }
    }

    // Squares of one alpha each. Every step paints all squares that are at least as opaque, so that no seams show between them.
    private static void PaintStrips(DisplayListBuilder mask, SizeF size, FilterParameter? parameter, Ramp ramp)
    {
        bool fromLeft = parameter is FilterParameter.DownRight or FilterParameter.UpRight;
        bool fromTop = parameter is not (FilterParameter.UpLeft or FilterParameter.UpRight);
        const int LastStep = (2 * StripSteps) - 2;
        double before = 0;
        foreach (double alpha in Enumerable.Range(0, LastStep + 1).Select(step => ramp.At(step / (double)LastStep)).Where(static alpha => alpha > 0).Distinct().Order())
        {
            var squares = new PathBuilder();
            for (int row = 0; row < StripSteps; row++)
            {
                for (int column = 0; column < StripSteps;)
                {
                    int end = column;
                    while (end < StripSteps && ramp.At(((fromLeft ? end : StripSteps - 1 - end) + (fromTop ? row : StripSteps - 1 - row)) / (double)LastStep) >= alpha)
                    {
                        end++;
                    }

                    if (end > column)
                    {
                        float left = column == 0 ? -Margin : size.Width * column / StripSteps;
                        float right = end == StripSteps ? size.Width + Margin : size.Width * end / StripSteps;
                        float top = row == 0 ? -Margin : size.Height * row / StripSteps;
                        float bottom = row == StripSteps - 1 ? size.Height + Margin : size.Height * (row + 1) / StripSteps;
                        TransitionFrame.AddPolygon(squares, [new(left, top), new(right, top), new(right, bottom), new(left, bottom)]);
                    }

                    column = end + 1;
                }
            }

            mask.FillPath(mask.AddPath(squares.ToPath()), mask.AddPaint(new SolidPaint(Shade(1 - ((1 - alpha) / (1 - before))))));
            before = alpha;
        }
    }

    // The angles are those of the box stretched to a square; the first stop is at the top and the others follow clockwise.
    private static void PaintTurn(DisplayListBuilder mask, SizeF size, GradientStops stops)
    {
        var turn = new Matrix3x2(0, -size.Height / 2, size.Width / 2, 0, size.Width / 2, size.Height / 2);
        Fill(mask, size, new SweepGradientPaint(default, 0, (float)(2 * Math.PI), stops, transform: turn));
    }

    private static void Fill(DisplayListBuilder mask, SizeF size, Paint paint)
    {
        mask.FillPath(mask.AddPath(TransitionFrame.Rectangle(-Margin, -Margin, size.Width + Margin, size.Height + Margin)), mask.AddPaint(paint));
    }

    private static ColorF Shade(double alpha)
    {
        return new ColorF(1, 1, 1, (float)alpha);
    }

    /// <summary>The alpha along the way of a filter.</summary>
    /// <param name="Q">The progress.</param>
    /// <param name="IsReversed">Whether the filter runs from the end of the way to its start.</param>
    /// <param name="IsComplement">Whether it takes away.</param>
    private readonly record struct Ramp(double Q, bool IsReversed, bool IsComplement)
    {
        internal double At(double way)
        {
            double alpha = GetAlpha(IsReversed ? 1 - way : way, Q);
            return IsComplement ? 1 - alpha : alpha;
        }

        /// <summary>Gets the stops of a gradient that is the whole way.</summary>
        internal GradientStops GetStops()
        {
            return GetStops((0, 1));
        }

        /// <summary>Gets the stops of a gradient made of ways, each from its start to its end on the gradient, which can lie before the start.</summary>
        internal GradientStops GetStops(params ReadOnlySpan<(double Start, double End)> ways)
        {
            double far = (1 + Front) * Q;
            double near = far - Front;
            var stops = new List<GradientStop>(4 * ways.Length);
            foreach ((double start, double end) in ways)
            {
                double[] knees = [0, IsReversed ? 1 - far : near, IsReversed ? 1 - near : far, 1];
                if (end < start)
                {
                    Array.Reverse(knees);
                }

                foreach (double knee in knees)
                {
                    double way = Math.Clamp(knee, 0, 1);
                    stops.Add(new GradientStop((float)(start + ((end - start) * way)), Shade(At(way))));
                }
            }

            return GradientStops.Create([.. stops]);
        }
    }
}
