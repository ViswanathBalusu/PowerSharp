// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Paints;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>
/// A double-precision reference of the linear, radial and rect gradients for the raster shader tests (TR-RAS-003), written from the
/// closed forms of spec 03 section 6.5, spec 25 section 6.5 and ISO 32000-2 section 8.7.4.5 and independent of the code under test: the
/// device pixel centre is mapped to paint space with a double inverse, t is computed in double, the stops are interpolated in double in
/// the sRGB space, and the colour is rounded half up to premultiplied 8 bits once at the end.
/// </summary>
/// <remarks>
/// The reference evaluators of S03.04 live in <c>PowerSharp.Graphics</c> and are internal to it, so this file computes the same closed
/// forms again. Only the <see cref="GradientSpace.Srgb"/> space is implemented; the paint fixtures of <c>tests/fixtures/paints</c> cover
/// linear-light interpolation.
/// </remarks>
internal static class GradientReference
{
    /// <summary>Gets the result of the reference at one pixel: whether it is painted, its t before the extend mapping, and its colour.</summary>
    internal readonly record struct Sample(bool Painted, double T, byte R, byte G, byte B, byte A);

    /// <summary>Maps a device pixel centre to paint space through the inverse of paint transform × current transform, in double.</summary>
    internal static (double X, double Y) ToPaint(Matrix3x2 paintTransform, Matrix3x2 current, double deviceX, double deviceY)
    {
        Matrix3x2 p = paintTransform;
        Matrix3x2 c = current;
        double m11 = ((double)p.M11 * c.M11) + ((double)p.M12 * c.M21);
        double m12 = ((double)p.M11 * c.M12) + ((double)p.M12 * c.M22);
        double m21 = ((double)p.M21 * c.M11) + ((double)p.M22 * c.M21);
        double m22 = ((double)p.M21 * c.M12) + ((double)p.M22 * c.M22);
        double m31 = ((double)p.M31 * c.M11) + ((double)p.M32 * c.M21) + c.M31;
        double m32 = ((double)p.M31 * c.M12) + ((double)p.M32 * c.M22) + c.M32;
        double determinant = (m11 * m22) - (m12 * m21);
        double u = deviceX - m31;
        double v = deviceY - m32;
        return (((u * m22) - (v * m21)) / determinant, ((m11 * v) - (m12 * u)) / determinant);
    }

    /// <summary>Maps an unbounded t into [0, 1] by an extend mode: pad clamps, repeat takes t − ⌊t⌋, reflect folds with period 2; t in [0, 1] is unchanged.</summary>
    internal static double Extend(double t, ExtendMode mode)
    {
        if (t >= 0.0 && t <= 1.0)
        {
            return t;
        }

        if (mode == ExtendMode.Pad)
        {
            return t < 0.0 ? 0.0 : 1.0;
        }

        if (mode == ExtendMode.Repeat)
        {
            return t - Math.Floor(t);
        }

        double m = t % 2.0;
        if (m < 0.0)
        {
            m += 2.0;
        }

        return m <= 1.0 ? m : 2.0 - m;
    }

    /// <summary>Gets the premultiplied 8-bit colour of the stops at a t in [0, 1], interpolated in sRGB.</summary>
    internal static (byte R, byte G, byte B, byte A) Ramp(GradientStops stops, AlphaInterpolation alpha, double t)
    {
        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        int lower = 0;
        while (lower + 1 < all.Length && all[lower + 1].Offset <= t)
        {
            lower++;
        }

        ColorF from = all[lower].Color;
        ColorF to = from;
        double f = 0.0;
        if (t >= all[0].Offset && lower + 1 < all.Length)
        {
            to = all[lower + 1].Color;
            f = (t - all[lower].Offset) / ((double)all[lower + 1].Offset - all[lower].Offset);
        }

        double a = Lerp(from.A, to.A, f);
        double r;
        double g;
        double b;
        if (alpha == AlphaInterpolation.Premultiplied)
        {
            // The premultiplied components are interpolated and are the result.
            r = Lerp((double)from.R * from.A, (double)to.R * to.A, f);
            g = Lerp((double)from.G * from.A, (double)to.G * to.A, f);
            b = Lerp((double)from.B * from.A, (double)to.B * to.A, f);
        }
        else
        {
            r = Lerp(from.R, to.R, f) * a;
            g = Lerp(from.G, to.G, f) * a;
            b = Lerp(from.B, to.B, f) * a;
        }

        return (Quantize(r), Quantize(g), Quantize(b), Quantize(a));
    }

    /// <summary>Gets t of a linear gradient: the projection onto the axis, or NaN for a degenerate axis.</summary>
    internal static double LinearT(LinearGradientPaint paint, double x, double y)
    {
        double dx = (double)paint.End.X - paint.Start.X;
        double dy = (double)paint.End.Y - paint.Start.Y;
        return (((x - paint.Start.X) * dx) + ((y - paint.Start.Y) * dy)) / ((dx * dx) + (dy * dy));
    }

    /// <summary>Gets s of a radial gradient: the largest root with r(s) ≥ 0 of the two-circle equation, solved in double.</summary>
    internal static bool RadialS(RadialGradientPaint paint, double x, double y, out double s)
    {
        double r0 = paint.FocalRadius;
        double dx = (double)paint.Center.X - paint.FocalCenter.X;
        double dy = (double)paint.Center.Y - paint.FocalCenter.Y;
        double dr = (double)paint.Radius - paint.FocalRadius;
        double qx = x - paint.FocalCenter.X;
        double qy = y - paint.FocalCenter.Y;

        // |q − s d|² = (r0 + s dr)²  ⇔  A s² − 2 B s + C = 0.
        double a = (dx * dx) + (dy * dy) - (dr * dr);
        double b = (qx * dx) + (qy * dy) + (r0 * dr);
        double c = (qx * qx) + (qy * qy) - (r0 * r0);
        var roots = new List<double>();
        if (a == 0.0)
        {
            if (b != 0.0)
            {
                roots.Add(c / (2.0 * b));
            }
        }
        else
        {
            double discriminant = (b * b) - (a * c);
            if (discriminant >= 0.0)
            {
                double root = Math.Sqrt(discriminant);
                roots.Add((b + root) / a);
                roots.Add((b - root) / a);
            }
        }

        roots.Sort();
        for (int i = roots.Count - 1; i >= 0; i--)
        {
            if (r0 + (roots[i] * dr) >= 0.0)
            {
                s = roots[i];
                return true;
            }
        }

        s = double.NaN;
        return false;
    }

    /// <summary>Gets t of a rect gradient: the larger of the two per-axis ratios, each 0 inside the focus extent and 1 with no room.</summary>
    internal static double RectT(RectGradientPaint paint, double x, double y)
    {
        RectangleF f = paint.Focus;
        RectangleF bounds = paint.Bounds;
        double tx = AxisRatio(x, f.X, (double)f.X + f.Width, bounds.X, (double)bounds.X + bounds.Width);
        double ty = AxisRatio(y, f.Y, (double)f.Y + f.Height, bounds.Y, (double)bounds.Y + bounds.Height);
        return Math.Max(tx, ty);
    }

    /// <summary>Evaluates the reference at a device pixel centre.</summary>
    internal static Sample At(Paint paint, Matrix3x2 current, double deviceX, double deviceY)
    {
        switch (paint)
        {
            case LinearGradientPaint linear:
                {
                    (double x, double y) = ToPaint(linear.Transform, current, deviceX, deviceY);
                    double t = LinearT(linear, x, y);
                    return Painted(linear.Stops, linear.AlphaInterpolation, t, Extend(t, linear.Extend));
                }

            case RadialGradientPaint radial:
                {
                    (double x, double y) = ToPaint(radial.Transform, current, deviceX, deviceY);
                    return RadialS(radial, x, y, out double s)
                        ? Painted(radial.Stops, radial.AlphaInterpolation, s, Extend(s, radial.Extend))
                        : default;
                }

            case RectGradientPaint rect:
                {
                    (double x, double y) = ToPaint(rect.Transform, current, deviceX, deviceY);
                    double t = RectT(rect, x, y);
                    return Painted(rect.Stops, rect.AlphaInterpolation, t, t);
                }

            default:
                throw new ArgumentException("Only linear, radial and rect gradients have a reference here.", nameof(paint));
        }
    }

    /// <summary>Renders a source into a fresh buffer of premultiplied RGBA8, row by row.</summary>
    internal static byte[] Render(SpanSource source, int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = pixels.AsSpan(y * width * 4, width * 4);
            if (source.Shader is { } shader)
            {
                shader.Shade(0, y, row);
            }
            else
            {
                for (int x = 0; x < width; x++)
                {
                    row[4 * x] = source.Red;
                    row[(4 * x) + 1] = source.Green;
                    row[(4 * x) + 2] = source.Blue;
                    row[(4 * x) + 3] = source.Alpha;
                }
            }
        }

        return pixels;
    }

    /// <summary>Creates the source of a paint through the shader factory.</summary>
    internal static SpanSource Create(Paint paint, Matrix3x2 current, int simdWidth = 0)
    {
        Assert.IsTrue(ShaderFactory.TryCreate(paint, current, RasterSimd.Select(simdWidth), out SpanSource source), "The factory must create a source for " + paint);
        return source;
    }

    /// <summary>
    /// Compares every pixel of a render with the reference within one 8-bit step. A pixel is skipped when the reference is discontinuous
    /// within 0.01 pixel of its centre (an edge of the painted region, the seam of a repeat, the switch between two roots), because a float
    /// evaluation may legitimately land on the other side there; <paramref name="maxSkipped"/> bounds how many pixels that may be.
    /// </summary>
    /// <returns>The number of pixels compared.</returns>
    internal static int AssertMatches(Paint paint, Matrix3x2 current, byte[] pixels, int width, int height, double maxSkipped = 0.02)
    {
        int compared = 0;
        int skipped = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double cx = x + 0.5;
                double cy = y + 0.5;
                Sample expected = At(paint, current, cx, cy);
                if (IsDiscontinuous(paint, current, cx, cy, expected))
                {
                    skipped++;
                    continue;
                }

                int i = ((y * width) + x) * 4;
                if (Math.Abs(pixels[i] - expected.R) > 1 || Math.Abs(pixels[i + 1] - expected.G) > 1
                    || Math.Abs(pixels[i + 2] - expected.B) > 1 || Math.Abs(pixels[i + 3] - expected.A) > 1)
                {
                    Assert.Fail(string.Create(
                        CultureInfo.InvariantCulture,
                        $"Pixel ({x}, {y}) of {paint} is ({pixels[i]}, {pixels[i + 1]}, {pixels[i + 2]}, {pixels[i + 3]}); the reference (t = {expected.T}) is ({expected.R}, {expected.G}, {expected.B}, {expected.A})."));
                }

                compared++;
            }
        }

        Assert.IsTrue(skipped <= maxSkipped * width * height, $"{skipped} pixels were skipped as discontinuous; at most {maxSkipped:P0} may be.");
        return compared;
    }

    /// <summary>
    /// Checks every sample of a paint fixture file (<c>tests/fixtures/paints</c>) that is not on a discontinuity, as its README asks of a
    /// rasterizer: the paint is drawn under <c>translate(0.5 − x, 0.5 − y)</c>, so that the centre of pixel (0, 0) is the sample point, and
    /// the pixel is compared with the expected colour within 2 ÷ 255 per component. The comparison is made on premultiplied components,
    /// because the straight value of an 8-bit pixel of low alpha carries more than that error by itself.
    /// </summary>
    /// <returns>The number of samples checked.</returns>
    internal static int AssertFixtures(string fileName)
    {
        const double Tolerance = 2.0 / 255.0;
        int checkedSamples = 0;
        foreach (PaintFixtureCase fixture in PaintFixtureLoader.Load(System.IO.Path.Combine(PaintFixtureLoader.FixtureDirectory, fileName)))
        {
            foreach (PaintFixtureSample sample in fixture.Samples)
            {
                if (sample.IsBoundary)
                {
                    continue;
                }

                var current = Matrix3x2.CreateTranslation(0.5f - sample.Point.X, 0.5f - sample.Point.Y);
                byte[] pixel = new byte[4];
                if (ShaderFactory.TryCreate(fixture.Paint, current, out SpanSource source))
                {
                    pixel = Render(source, 1, 1);
                }

                ColorF e = sample.Expected;
                double[] expected = [(double)e.R * e.A, (double)e.G * e.A, (double)e.B * e.A, e.A];
                for (int channel = 0; channel < 4; channel++)
                {
                    double actual = pixel[channel] / 255.0;
                    Assert.IsTrue(
                        Math.Abs(actual - expected[channel]) <= Tolerance,
                        string.Create(CultureInfo.InvariantCulture, $"{fixture.DisplayName} at ({sample.Point.X}, {sample.Point.Y}): channel {channel} is {actual}, expected {expected[channel]} (premultiplied)."));
                }

                checkedSamples++;
            }
        }

        return checkedSamples;
    }

    private static bool IsDiscontinuous(Paint paint, Matrix3x2 current, double x, double y, Sample centre)
    {
        const double Offset = 0.01;
        ReadOnlySpan<(double X, double Y)> around = [(-Offset, 0.0), (Offset, 0.0), (0.0, -Offset), (0.0, Offset)];
        foreach ((double dx, double dy) in around)
        {
            Sample neighbour = At(paint, current, x + dx, y + dy);
            if (neighbour.Painted != centre.Painted
                || Math.Abs(neighbour.R - centre.R) > 8 || Math.Abs(neighbour.G - centre.G) > 8
                || Math.Abs(neighbour.B - centre.B) > 8 || Math.Abs(neighbour.A - centre.A) > 8)
            {
                return true;
            }
        }

        return false;
    }

    private static Sample Painted(GradientStops stops, AlphaInterpolation alpha, double t, double mapped)
    {
        (byte r, byte g, byte b, byte a) = Ramp(stops, alpha, mapped);
        return new Sample(true, t, r, g, b, a);
    }

    private static double AxisRatio(double value, double focusMin, double focusMax, double boundsMin, double boundsMax)
    {
        double distance;
        double room;
        if (value < focusMin)
        {
            distance = focusMin - value;
            room = focusMin - boundsMin;
        }
        else if (value > focusMax)
        {
            distance = value - focusMax;
            room = boundsMax - focusMax;
        }
        else
        {
            return 0.0;
        }

        return room > 0.0 ? Math.Min(distance / room, 1.0) : 1.0;
    }

    private static double Lerp(double from, double to, double f)
    {
        return (from * (1.0 - f)) + (to * f);
    }

    private static byte Quantize(double value)
    {
        double scaled = Math.Floor((Math.Clamp(value, 0.0, 1.0) * 255.0) + 0.5);
        return (byte)scaled;
    }
}
