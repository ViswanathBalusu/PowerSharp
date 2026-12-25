// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>Makes gradient fills of axial shadings and of radial ones with one center (spec 31 section 6.6.5, FR-IMP-295, FR-IMP-296, SR-IMP-007).</summary>
internal static class GradientConverter
{
    /// <summary>The most stops of a gradient.</summary>
    public const int MaxStops = 10;

    private const double SimilarityTolerance = 0.01;
    private const double CenterTolerance = 1e-3;

    /// <summary>Makes the fill of a shape.</summary>
    /// <param name="shading">The shading.</param>
    /// <param name="matrix">The matrix from the shading to the slide in points.</param>
    /// <param name="background">The color where the shading paints nothing, or <see langword="null"/>.</param>
    /// <param name="alpha">The opacity.</param>
    /// <param name="bounds">The bounds of the shape on the slide in points.</param>
    /// <returns>The fill, which is <see cref="Fill.None"/> when the shading paints nothing there, or <see langword="null"/> when no gradient shows the shading.</returns>
    public static Fill? Convert(PdfShading shading, in PdfMatrix matrix, PdfRgb? background, double alpha, in PdfRectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(shading);
        if (!matrix.TryInvert(out PdfMatrix inverse) || (shading.Box is { } box && !Contains(box, inverse.TransformBounds(bounds))))
        {
            return null;
        }

        return shading switch
        {
            AxialShading axial => ConvertAxial(axial, inverse, background, alpha, bounds),
            RadialShading radial => ConvertRadial(radial, matrix, background, alpha, bounds),
            _ => null,
        };
    }

    private static Fill ConvertAxial(AxialShading shading, in PdfMatrix inverse, PdfRgb? background, double alpha, in PdfRectangle bounds)
    {
        double dx = shading.End.X - shading.Start.X;
        double dy = shading.End.Y - shading.Start.Y;
        double squared = (dx * dx) + (dy * dy);
        var ramp = new Ramp(shading.Color, shading.First, shading.Last, shading.ExtendStart, shading.ExtendEnd, background, alpha);

        // The parameter of the shading is t = gx x + gy y + c on the slide, so the gradient runs along (gx, gy) even when the matrix is not a similarity.
        double gx = ((inverse.A * dx) + (inverse.B * dy)) / squared;
        double gy = ((inverse.C * dx) + (inverse.D * dy)) / squared;
        double constant = (((inverse.E - shading.Start.X) * dx) + ((inverse.F - shading.Start.Y) * dy)) / squared;
        double middle = (gx * (bounds.X0 + bounds.X1) / 2) + (gy * (bounds.Y0 + bounds.Y1) / 2) + constant;
        double reach = ((Math.Abs(gx) * bounds.Width) + (Math.Abs(gy) * bounds.Height)) / 2;
        return double.IsFinite(middle) && double.IsFinite(reach)
            ? ramp.CreateFill(middle - reach, middle + reach, new LinearShading(ToAngle(gx, gy), scaled: false), null)
            : ramp.Outside;
    }

    private static Fill? ConvertRadial(RadialShading shading, in PdfMatrix matrix, PdfRgb? background, double alpha, in PdfRectangle bounds)
    {
        double largest = Math.Max(shading.StartRadius, shading.EndRadius);
        double growth = shading.EndRadius - shading.StartRadius;
        double across = DeterministicMath.Hypot(matrix.A, matrix.B);
        double down = DeterministicMath.Hypot(matrix.C, matrix.D);
        PdfPoint center = matrix.Transform(shading.Start);
        if (!(Math.Abs(growth) > CenterTolerance * largest)
            || DeterministicMath.Hypot(shading.End.X - shading.Start.X, shading.End.Y - shading.Start.Y) > CenterTolerance * largest
            || Math.Abs(across - down) > SimilarityTolerance * across
            || Math.Abs((matrix.A * matrix.C) + (matrix.B * matrix.D)) > SimilarityTolerance * across * down
            || bounds.IsEmpty
            || !(center.X >= bounds.X0 && center.X <= bounds.X1 && center.Y >= bounds.Y0 && center.Y <= bounds.Y1))
        {
            return null;
        }

        // The last circle goes around the tile, so the tile is one around the center that contains the shape.
        double halfWidth = Math.Max(center.X - bounds.X0, bounds.X1 - center.X);
        double halfHeight = Math.Max(center.Y - bounds.Y0, bounds.Y1 - center.Y);
        double x = (center.X - bounds.X0) / bounds.Width;
        double y = (center.Y - bounds.Y0) / bounds.Height;
        RelativeRect? tile = null;
        if (Math.Abs(x - 0.5) <= CenterTolerance && Math.Abs(y - 0.5) <= CenterTolerance)
        {
            (x, y) = (0.5, 0.5);
        }
        else
        {
            double w = halfWidth / bounds.Width;
            double h = halfHeight / bounds.Height;
            tile = new RelativeRect(Ratio.FromFraction(x - w), Ratio.FromFraction(y - h), Ratio.FromFraction(1 - x - w), Ratio.FromFraction(1 - y - h));
        }

        var focus = new RelativeRect(Ratio.FromFraction(x), Ratio.FromFraction(y), Ratio.FromFraction(1 - x), Ratio.FromFraction(1 - y));
        double radius = DeterministicMath.Hypot(halfWidth, halfHeight) / matrix.MeanScale;
        var ramp = new Ramp(shading.Color, shading.First, shading.Last, shading.ExtendStart, shading.ExtendEnd, background, alpha);
        return ramp.CreateFill(-shading.StartRadius / growth, (radius - shading.StartRadius) / growth, new PathShading(PathShadeKind.Circle, focus), tile);
    }

    private static Angle ToAngle(double x, double y)
    {
        return Angle.FromDegrees(DeterministicMath.Atan2(y, x) * 180 / Math.PI).Normalize();
    }

    private static bool Contains(in PdfRectangle outer, in PdfRectangle inner)
    {
        double margin = 1e-6 * (outer.Width + outer.Height);
        return outer.X0 <= inner.X0 + margin && outer.Y0 <= inner.Y0 + margin && outer.X1 >= inner.X1 - margin && outer.Y1 >= inner.Y1 - margin;
    }

    // The colors of a shading along its parameter, from 0 at the start to 1 at the end.
    private sealed class Ramp(ShadingColor color, double first, double last, bool extendStart, bool extendEnd, PdfRgb? background, double alpha)
    {
        private const int FirstSamples = 32;
        private const int MaxSamples = 1024;

        // The error of a channel that a stop is worth.
        private const double ColorTolerance = 2;

        // The length of the parameter below which a sample is not divided further.
        private const double MinInterval = 1.0 / 65536;

        // How far a shape reaches out of the axis without showing what is there.
        private const double EndTolerance = 1e-4;

        // What shows where the shading paints nothing.
        public Fill Outside => background is { } value ? PaintMapper.ToSolid(value, alpha) : Fill.None;

        // Makes the gradient from the parameters of its positions 0 and 1.
        public Fill CreateFill(double start, double end, GradientShading shading, RelativeRect? tile)
        {
            double a = Math.Clamp(start, 0, 1);
            double b = Math.Clamp(end, 0, 1);
            if (Math.Abs(b - a) <= double.Epsilon)
            {
                // The shape lies in front of the start or behind the end, or is flat in the direction of the axis.
                bool paints = start < 0 ? extendStart : start <= 1 || extendEnd;
                return paints ? PaintMapper.ToSolid(At(a), alpha) : Outside;
            }

            bool padStart = (start < -EndTolerance && !extendStart) || (start > 1 + EndTolerance && !extendEnd);
            bool padEnd = (end < -EndTolerance && !extendStart) || (end > 1 + EndTolerance && !extendEnd);
            List<(double T, PdfRgb Color)> samples = Reduce(Sample(a, b), MaxStops - (padStart ? 1 : 0) - (padEnd ? 1 : 0));
            if (alpha >= 1 && !padStart && !padEnd && IsBlendedInLight(samples, start, end))
            {
                double middle = (samples[0].T + samples[1].T) / 2;
                samples.Insert(1, (middle, At(middle)));
            }

            List<GradientStop> stops = [];
            if (padStart)
            {
                stops.Add(Pad(samples[0]));
            }

            foreach ((double t, PdfRgb value) in samples)
            {
                stops.Add(new GradientStop(Position(t), PaintMapper.ToColor(value, alpha)));
            }

            if (padEnd)
            {
                stops.Add(Pad(samples[^1]));
            }

            return new GradientFill(stops, shading, tile, TileFlip.None, rotateWithShape: true);

            Ratio Position(double t)
            {
                return Ratio.FromFraction(Math.Clamp((t - start) / (end - start), 0, 1));
            }

            // A second stop at the same position. Without a background it has the same color, so that no other color shows at the edge.
            GradientStop Pad((double T, PdfRgb Color) edge)
            {
                return new GradientStop(Position(edge.T), background is { } value ? PaintMapper.ToColor(value, alpha) : PaintMapper.ToColor(edge.Color, 0));
            }
        }

        // PowerPoint blends two stops at the ends, and three of which the last is like the first, in light and with a bent curve (spec 24 FR-SCN-094).
        // It blends all others as PDF does, so one more stop is enough.
        private static bool IsBlendedInLight(List<(double T, PdfRgb Color)> samples, double start, double end)
        {
            return Math.Abs(samples[0].T - start) <= EndTolerance && Math.Abs(samples[^1].T - end) <= EndTolerance
                && (samples.Count == 2 || (samples.Count == 3 && samples[0].Color == samples[2].Color));
        }

        private static double GetError((double T, PdfRgb Color) from, (double T, PdfRgb Color) value, (double T, PdfRgb Color) to)
        {
            double part = (value.T - from.T) / (to.T - from.T);
            return Math.Max(
                Math.Abs(from.Color.R + (part * (to.Color.R - from.Color.R)) - value.Color.R),
                Math.Max(
                    Math.Abs(from.Color.G + (part * (to.Color.G - from.Color.G)) - value.Color.G),
                    Math.Abs(from.Color.B + (part * (to.Color.B - from.Color.B)) - value.Color.B)));
        }

        // Adds the sample that the lines between the stops miss most, until none is missed by more than the tolerance.
        private static List<(double T, PdfRgb Color)> Reduce(List<(double T, PdfRgb Color)> samples, int most)
        {
            List<int> kept = [0, samples.Count - 1];
            while (kept.Count < most)
            {
                double largest = ColorTolerance;
                int found = -1;
                int place = 0;
                for (int k = 1; k < kept.Count; k++)
                {
                    for (int i = kept[k - 1] + 1; i < kept[k]; i++)
                    {
                        double error = GetError(samples[kept[k - 1]], samples[i], samples[kept[k]]);
                        if (error > largest)
                        {
                            (largest, found, place) = (error, i, k);
                        }
                    }
                }

                if (found < 0)
                {
                    break;
                }

                kept.Insert(place, found);
            }

            return kept.ConvertAll(index => samples[index]);
        }

        private PdfRgb At(double t)
        {
            return color.Evaluate([first + (t * (last - first))]);
        }

        private List<(double T, PdfRgb Color)> Sample(double a, double b)
        {
            List<(double T, PdfRgb Color)> samples = [(a, At(a))];
            for (int i = 1; i <= FirstSamples; i++)
            {
                double t = i == FirstSamples ? b : a + ((b - a) * i / FirstSamples);
                Refine(samples, samples[^1], (t, At(t)));
            }

            return samples;
        }

        private void Refine(List<(double T, PdfRgb Color)> samples, (double T, PdfRgb Color) from, (double T, PdfRgb Color) to)
        {
            double middle = (from.T + to.T) / 2;
            if (Math.Abs(to.T - from.T) > MinInterval && samples.Count < MaxSamples)
            {
                (double T, PdfRgb Color) half = (middle, At(middle));
                if (GetError(from, half, to) > ColorTolerance)
                {
                    Refine(samples, from, half);
                    Refine(samples, half, to);
                    return;
                }
            }

            samples.Add(to);
        }
    }
}
