// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Animation.Formulas;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>
/// The reveals of the transitions whose front is soft. The alpha at a point is <c>S(((1 + e) q - d) / e)</c>: d is the normalized distance of the point from where the reveal starts, e the width of the front in the same
/// measure and S the smooth step. The distances and widths were read from the frames of videos that PowerPoint 16.0 (build 20625) exported, with an error of about 0.02 in alpha (docs/spec/20-animation-transitions.md section 6.10).
/// </summary>
internal static class SoftReveals
{
    /// <summary>The width of the front of wipe, split and strips: it is as wide as the page.</summary>
    internal const double WideFront = 1;

    /// <summary>The width of the front of circle, diamond, plus and wedge.</summary>
    internal const double NarrowFront = 1 / 3.0;

    /// <summary>The width of the front of a spoke, in the angle between two spokes.</summary>
    internal const double SpokeFront = 1 / 8.0;

    internal const int BarsOnShortSide = 72;
    private const int Samples = 48;
    private const int SpokeSamples = 64;

    /// <summary>Gets the alpha of the slide that comes.</summary>
    /// <param name="distance">The normalized distance from the start of the reveal.</param>
    /// <param name="front">The width of the front.</param>
    /// <param name="q">The progress.</param>
    /// <returns>The alpha.</returns>
    internal static double GetAlpha(double distance, double front, double q)
    {
        return TransitionEasing.SmoothStep((((1 + front) * q) - distance) / front);
    }

    /// <summary>Paints the mask of a kind on a sub-list of the size of the page.</summary>
    internal static void Paint(TransitionKind kind, TransitionOptions options, SizeF size, double q, DisplayListBuilder mask)
    {
        float w = size.Width;
        float h = size.Height;
        var center = new Vector2(w / 2, h / 2);
        switch (kind)
        {
            case TransitionKind.Wipe:
                (Vector2 from, Vector2 to) = ((SideDirectionOptions)options).Direction switch
                {
                    SideDirection.Left => (new Vector2(w, 0), Vector2.Zero),
                    SideDirection.Right => (Vector2.Zero, new Vector2(w, 0)),
                    SideDirection.Up => (new Vector2(0, h), Vector2.Zero),
                    _ => (Vector2.Zero, new Vector2(0, h)),
                };
                PaintLine(mask, size, from, to, t => GetAlpha(t, WideFront, q));
                break;
            case TransitionKind.Split:
                var split = (SplitOptions)options;
                Vector2 across = split.Orientation == TransitionOrientation.Vertical ? new Vector2(w, 0) : new Vector2(0, h);
                PaintLine(mask, size, Vector2.Zero, across, t =>
                {
                    double away = Math.Abs((2 * t) - 1);
                    return GetAlpha(split.Direction == InOutDirection.In ? 1 - away : away, WideFront, q);
                });
                break;
            case TransitionKind.Strips:
                CornerDirection corner = ((CornerDirectionOptions)options).Direction;
                float x = corner is CornerDirection.LeftUp or CornerDirection.LeftDown ? -1 : 1;
                float y = corner is CornerDirection.LeftUp or CornerDirection.RightUp ? -1 : 1;

                // The gradient runs straight across the lines of equal distance, which are parallel to the other diagonal of the page.
                var gradient = new Vector2(x / (2 * w), y / (2 * h));
                var start = new Vector2(x < 0 ? w : 0, y < 0 ? h : 0);
                PaintLine(mask, size, start, start + (gradient / gradient.LengthSquared()), t => GetAlpha(t, WideFront, q));
                break;
            case TransitionKind.Circle:
                float radius = center.Length();
                Fill(mask, size, new RadialGradientPaint(new PointF(center.X, center.Y), 0, new PointF(center.X, center.Y), radius, Sample(t => GetAlpha(t, NarrowFront, q))));
                break;
            case TransitionKind.Diamond:
                // Both diagonal distances run from -1 to 1 in paint space, and the larger one is |x| / w + |y| / h.
                var rhombus = new Matrix3x2(w / 2, h / 2, w / 2, -h / 2, center.X, center.Y);
                Fill(mask, size, new RectGradientPaint(new RectangleF(0, 0, 0, 0), new RectangleF(-1, -1, 2, 2), Sample(t => GetAlpha(t, NarrowFront, q)), transform: rhombus));
                break;
            case TransitionKind.Plus:
                PaintLine(mask, size, Vector2.Zero, new Vector2(w, 0), t => GetAlpha(Math.Abs((2 * t) - 1), NarrowFront, q));
                PaintLine(mask, size, Vector2.Zero, new Vector2(0, h), t => GetAlpha(Math.Abs((2 * t) - 1), NarrowFront, q));
                break;
            case TransitionKind.Wedge:
                PaintTurn(mask, size, 1, t => GetAlpha(1 - Math.Abs((2 * t) - 1), NarrowFront, q));
                break;
            default:
                bool isClockwise = kind == TransitionKind.Wheel;
                PaintTurn(mask, size, ((WheelOptions)options).Spokes, t => GetAlpha(isClockwise ? t : 1 - t, SpokeFront, q));
                break;
        }
    }

    /// <summary>Paints bars that appear at random times.</summary>
    internal static void PaintBars(DisplayListBuilder mask, SizeF size, bool isUpright, SeededRandom random, double q)
    {
        // As many bars on both sides of the page for the same length.
        float extent = isUpright ? size.Width : size.Height;
        float shorter = Math.Min(size.Width, size.Height);
        int count = shorter > 0 ? (int)Math.Clamp(Math.Round((double)BarsOnShortSide * extent / shorter), 2, 512) : 2;
        var stops = new GradientStop[count];
        for (int i = 0; i < count; i++)
        {
            stops[i] = new GradientStop(i / (float)(count - 1), Shade(GetAlpha(random.DoubleAt((ulong)i), WideFront, q)));
        }

        Fill(mask, size, new LinearGradientPaint(default, isUpright ? new PointF(size.Width, 0) : new PointF(0, size.Height), GradientStops.Create(stops)));
    }

    private static void PaintLine(DisplayListBuilder mask, SizeF size, Vector2 from, Vector2 to, Func<double, double> alpha)
    {
        Fill(mask, size, new LinearGradientPaint(new PointF(from.X, from.Y), new PointF(to.X, to.Y), Sample(alpha)));
    }

    // The angles are those of the page stretched to a square; the first stop is at the top and the others follow clockwise.
    private static void PaintTurn(DisplayListBuilder mask, SizeF size, int sectors, Func<double, double> alpha)
    {
        var stops = new GradientStop[sectors * (SpokeSamples + 1)];
        int count = 0;
        for (int sector = 0; sector < sectors; sector++)
        {
            for (int i = 0; i <= SpokeSamples; i++)
            {
                double t = i / (double)SpokeSamples;
                stops[count++] = new GradientStop((float)((sector + t) / sectors), Shade(alpha(t)));
            }
        }

        var turn = new Matrix3x2(0, -size.Height / 2, size.Width / 2, 0, size.Width / 2, size.Height / 2);
        Fill(mask, size, new SweepGradientPaint(default, 0, (float)(2 * Math.PI), GradientStops.Create(stops), transform: turn));
    }

    private static GradientStops Sample(Func<double, double> alpha)
    {
        var stops = new GradientStop[Samples + 1];
        for (int i = 0; i <= Samples; i++)
        {
            double t = i / (double)Samples;
            stops[i] = new GradientStop((float)t, Shade(alpha(t)));
        }

        return GradientStops.Create(stops);
    }

    private static ColorF Shade(double alpha)
    {
        return new ColorF(1, 1, 1, (float)alpha);
    }

    private static void Fill(DisplayListBuilder mask, SizeF size, Paint paint)
    {
        mask.FillPath(mask.AddPath(TransitionFrame.Rectangle(0, 0, size.Width, size.Height)), mask.AddPaint(paint));
    }
}
