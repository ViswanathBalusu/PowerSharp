// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>A float64 implementation of W3C Compositing and Blending Level 1 on premultiplied colours (T25.14.04).</summary>
internal static class W3cCompositingReference
{
    internal readonly record struct Color(double R, double G, double B, double A)
    {
        internal static Color FromBytes(ReadOnlySpan<byte> p)
        {
            return new Color(p[0] / 255.0, p[1] / 255.0, p[2] / 255.0, p[3] / 255.0);
        }

        internal Color Times(double factor)
        {
            return new Color(R * factor, G * factor, B * factor, A * factor);
        }
    }

    /// <summary>Source-over with a blend mode: c = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B(C_b, C_s).</summary>
    internal static Color Composite(Color s, Color b, BlendMode mode)
    {
        double[] cs = Straight(s);
        double[] cb = Straight(b);
        double[] blended = mode switch
        {
            BlendMode.Hue => SetLum(SetSat(cs, Sat(cb)), Lum(cb)),
            BlendMode.Saturation => SetLum(SetSat(cb, Sat(cs)), Lum(cb)),
            BlendMode.Color => SetLum(cs, Lum(cb)),
            BlendMode.Luminosity => SetLum(cb, Lum(cs)),
            _ => [Separable(mode, cb[0], cs[0]), Separable(mode, cb[1], cs[1]), Separable(mode, cb[2], cs[2])],
        };
        double both = s.A * b.A;
        return new Color(
            (s.R * (1 - b.A)) + (b.R * (1 - s.A)) + (both * blended[0]),
            (s.G * (1 - b.A)) + (b.G * (1 - s.A)) + (both * blended[1]),
            (s.B * (1 - b.A)) + (b.B * (1 - s.A)) + (both * blended[2]),
            s.A + (b.A * (1 - s.A)));
    }

    /// <summary>
    /// The result of a non-isolated group without its backdrop: c = c_n − c_0 (1 − α_g), limited to a premultiplied colour. The caller
    /// passes the kept part c_0 (1 − α_g).
    /// </summary>
    internal static Color RemoveBackdrop(Color composite, Color kept, double groupAlpha)
    {
        return new Color(
            Math.Clamp(composite.R - kept.R, 0, groupAlpha),
            Math.Clamp(composite.G - kept.G, 0, groupAlpha),
            Math.Clamp(composite.B - kept.B, 0, groupAlpha),
            groupAlpha);
    }

    /// <summary>The value of a luminosity mask pixel over black, with the BT.709 weights of spec 25 section 6.4.</summary>
    internal static double Luminosity(Color mask)
    {
        return ((54 * mask.R) + (183 * mask.G) + (19 * mask.B)) / 256.0;
    }

    private static double[] Straight(Color c)
    {
        return c.A == 0 ? [0, 0, 0] : [c.R / c.A, c.G / c.A, c.B / c.A];
    }

    private static double Separable(BlendMode mode, double cb, double cs)
    {
        switch (mode)
        {
            case BlendMode.Multiply:
                return cb * cs;
            case BlendMode.Screen:
                return cb + cs - (cb * cs);
            case BlendMode.Overlay:
                return HardLight(cs, cb);
            case BlendMode.Darken:
                return Math.Min(cb, cs);
            case BlendMode.Lighten:
                return Math.Max(cb, cs);
            case BlendMode.ColorDodge:
                return cb == 0 ? 0 : cs >= 1 ? 1 : Math.Min(1, cb / (1 - cs));
            case BlendMode.ColorBurn:
                return cb >= 1 ? 1 : cs <= 0 ? 0 : 1 - Math.Min(1, (1 - cb) / cs);
            case BlendMode.HardLight:
                return HardLight(cb, cs);
            case BlendMode.SoftLight:
                double d = cb <= 0.25 ? (((16 * cb) - 12) * cb + 4) * cb : Math.Sqrt(cb);
                return cs <= 0.5 ? cb - ((1 - (2 * cs)) * cb * (1 - cb)) : cb + (((2 * cs) - 1) * (d - cb));
            case BlendMode.Difference:
                return Math.Abs(cb - cs);
            case BlendMode.Exclusion:
                return cb + cs - (2 * cb * cs);
            default:
                return cs;
        }
    }

    private static double HardLight(double cb, double cs)
    {
        return cs <= 0.5 ? cb * 2 * cs : cb + ((2 * cs) - 1) - (cb * ((2 * cs) - 1));
    }

    private static double Lum(double[] c)
    {
        return (0.3 * c[0]) + (0.59 * c[1]) + (0.11 * c[2]);
    }

    private static double Sat(double[] c)
    {
        return Math.Max(c[0], Math.Max(c[1], c[2])) - Math.Min(c[0], Math.Min(c[1], c[2]));
    }

    private static double[] SetLum(double[] c, double l)
    {
        double d = l - Lum(c);
        double[] r = [c[0] + d, c[1] + d, c[2] + d];
        double lum = Lum(r);
        double n = Math.Min(r[0], Math.Min(r[1], r[2]));
        double x = Math.Max(r[0], Math.Max(r[1], r[2]));
        for (int i = 0; i < 3; i++)
        {
            if (n < 0)
            {
                r[i] = lum + ((r[i] - lum) * lum / (lum - n));
            }

            if (x > 1)
            {
                r[i] = lum + ((r[i] - lum) * (1 - lum) / (x - lum));
            }
        }

        return r;
    }

    private static double[] SetSat(double[] c, double s)
    {
        int max = c[0] >= c[1] ? (c[0] >= c[2] ? 0 : 2) : (c[1] >= c[2] ? 1 : 2);
        int min = c[0] <= c[1] ? (c[0] <= c[2] ? 0 : 2) : (c[1] <= c[2] ? 1 : 2);
        double[] r = [0, 0, 0];
        if (c[max] > c[min])
        {
            int mid = 3 - max - min;
            r[mid] = (c[mid] - c[min]) * s / (c[max] - c[min]);
            r[max] = s;
        }

        return r;
    }
}
