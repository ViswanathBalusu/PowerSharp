// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Imaging.Tests.Color;

/// <summary>Builds synthetic profiles with lookup tables after ICC.1:2022 sections 10.10 to 10.13: a printer of invented inks, a CIELAB space, and an RGB device.</summary>
internal static class IccTestLut
{
    /// <summary>The profiles whose reference colours <see cref="LutProfileTests"/> records.</summary>
    internal static IReadOnlyList<(string Name, byte[] Data)> Corpus()
    {
        return
        [
            ("cmyk-mft2", Printer("CMYK", 4, 6, wide: true)),
            ("cmyk-mft1", Printer("CMYK", 4, 7, wide: false)),
            ("lab-mft2", IccTestProfile.Build("Lab ", "Lab ", 2, White, ("A2B0", Table(3, 2, wide: true, s_straight, Identity)))),
            ("lab-mft1", IccTestProfile.Build("Lab ", "Lab ", 2, White, ("A2B0", Table(3, 2, wide: false, s_straight, Identity)))),
            ("rgb-mab", IccTestProfile.Build("RGB ", "XYZ ", 4, White, ("A2B0", Elements(true)))),
            ("rgb-mab-matrix", IccTestProfile.Build("RGB ", "XYZ ", 4, White, ("A2B0", Elements(false)))),
            ("inks6-mft2", Printer("6CLR", 6, 3, wide: true)),
        ];
    }

    private static readonly double[] s_matrix = [0.21, 0.19, 0.07, 0.11, 0.36, 0.03, 0.01, 0.05, 0.35, 0.002, 0.001, 0.003];

    private static readonly int[] s_identity = [1, 0, 0, 0, 1, 0, 0, 0, 1];

    private static readonly double[] s_straight = [0, 0.25, 0.5, 0.75, 1];

    // Dot gain: the paper gets more ink than was asked for.
    private static readonly double[] s_gain = [0, 0.18, 0.34, 0.48, 0.61, 0.72, 0.82, 0.92, 1];

    internal static (string, byte[]) White => ("wtpt", IccTestProfile.Xyz(0.8, 0.83, 0.68));

    /// <summary>A printer whose perceptual table is lighter than its colorimetric one.</summary>
    internal static byte[] Printer(string space, int inks, int grid, bool wide)
    {
        byte[] profile = IccTestProfile.Build(
            space,
            "Lab ",
            2,
            White,
            ("A2B0", Table(inks, grid, wide, s_gain, values => Print(values, 6))),
            ("A2B1", Table(inks, grid, wide, s_gain, values => Print(values, 0))));
        "prtr"u8.CopyTo(profile.AsSpan(12));
        return profile;
    }

    // Every ink takes a part of the lightness and moves the hue; what is on the paper takes from what comes next.
    private static double[] Print(double[] inks, double lift)
    {
        ReadOnlySpan<(double Dark, double A, double B)> effects = [(0.42, -38, -48), (0.5, 74, -4), (0.09, -6, 90), (0.86, 0, 0), (0.3, 50, 60), (0.45, -60, 25)];
        double light = 1;
        double a = 0;
        double b = 0;
        for (int i = 0; i < inks.Length; i++)
        {
            (double dark, double alongA, double alongB) = effects[i];
            double left = light;
            light *= 1 - (dark * inks[i]);
            a = (a * (1 - (0.3 * inks[i]))) + (alongA * inks[i] * left);
            b = (b * (1 - (0.3 * inks[i]))) + (alongB * inks[i] * left);
        }

        double l = lift + ((100 - lift) * light);
        return [l / 100, (a * light + 128) / 255, (b * light + 128) / 255];
    }

    private static double[] Identity(double[] values)
    {
        return values;
    }

    /// <summary>An mft1 or mft2 element that gives PCSLAB; <paramref name="color"/> gives the encoding of ICC.1:2022 table 12 for the nodes.</summary>
    internal static byte[] Table(int inputs, int grid, bool wide, double[] curve, Func<double[], double[]> color)
    {
        var data = new List<byte>();
        data.AddRange(Encoding.ASCII.GetBytes(wide ? "mft2" : "mft1"));
        data.AddRange([0, 0, 0, 0, (byte)inputs, 3, (byte)grid, 0]);
        foreach (int one in s_identity)
        {
            data.AddRange(IccTestProfile.U32((uint)one << 16));
        }

        int entries = wide ? 33 : 256;
        if (wide)
        {
            data.AddRange([0, (byte)entries, 0, 2]);
        }

        for (int c = 0; c < inputs; c++)
        {
            for (int i = 0; i < entries; i++)
            {
                Add(data, Curve(curve, i / (double)(entries - 1)), wide);
            }
        }

        int nodes = 1;
        for (int c = 0; c < inputs; c++)
        {
            nodes *= grid;
        }

        double[] values = new double[inputs];
        for (int node = 0; node < nodes; node++)
        {
            int rest = node;
            for (int c = inputs - 1; c >= 0; c--)
            {
                values[c] = rest % grid / (double)(grid - 1);
                rest /= grid;
            }

            foreach (double value in color(values))
            {
                Add(data, wide ? value * 65280 / 65535 : value, wide);
            }
        }

        for (int c = 0; c < 3; c++)
        {
            for (int i = 0; i < (wide ? 2 : 256); i++)
            {
                Add(data, i / (wide ? 1.0 : 255.0), wide);
            }
        }

        return [.. data];
    }

    /// <summary>An mAB element to PCSXYZ: with a table of colours, A curves, M curves, matrix and B curves, or without the first two.</summary>
    internal static byte[] Elements(bool withColors, bool toDevice = false)
    {
        // The B curves have a length that is not a multiple of four, so the next curve starts after padding.
        byte[] identity = [.. IccTestProfile.Curve(0, 20000, 65535), 0, 0];
        byte[] gamma = IccTestProfile.Parametric(0, 2.2);
        byte[] table = [.. IccTestProfile.Curve(0, 9000, 30000, 65535)];
        var body = new List<byte>();
        int curves = Append(body, [.. identity, .. identity, .. identity]);
        int matrix = Append(body, [.. s_matrix.SelectMany(static value => IccTestProfile.U32((uint)Math.Round(value * 65536)))]);
        int middle = Append(body, [.. gamma, .. gamma, .. gamma]);
        int colors = 0;
        int first = 0;
        if (withColors)
        {
            var grid = new List<byte>([4, 3, 5, .. new byte[13], 2, 0, 0, 0]);
            for (int r = 0; r < 4; r++)
            {
                for (int g = 0; g < 3; g++)
                {
                    for (int b = 0; b < 5; b++)
                    {
                        (double x, double y, double z) = (r / 3.0, g / 2.0, b / 4.0);
                        Add(grid, (0.9 * x) + (0.1 * y * z), true);
                        Add(grid, (0.85 * y) + (0.15 * x * x), true);
                        Add(grid, (0.8 * z) + (0.2 * y * (1 - x)), true);
                    }
                }
            }

            colors = Append(body, [.. grid]);
            first = Append(body, [.. table, .. table, .. table]);
        }

        return
        [
            .. toDevice ? "mBA "u8 : "mAB "u8, 0, 0, 0, 0, 3, 3, 0, 0,
            .. new[] { curves, matrix, middle, colors, first }.SelectMany(static offset => IccTestProfile.U32((uint)offset)),
            .. body,
        ];
    }

    private static int Append(List<byte> body, byte[] element)
    {
        while (body.Count % 4 != 0)
        {
            body.Add(0);
        }

        int offset = 32 + body.Count;
        body.AddRange(element);
        return offset;
    }

    private static double Curve(double[] points, double x)
    {
        double position = x * (points.Length - 1);
        int low = Math.Min((int)position, points.Length - 2);
        return points[low] + ((position - low) * (points[low + 1] - points[low]));
    }

    private static void Add(List<byte> data, double value, bool wide)
    {
        int rounded = (int)Math.Round(Math.Clamp(value, 0, 1) * (wide ? 65535 : 255));
        if (wide)
        {
            data.Add((byte)(rounded >> 8));
        }

        data.Add((byte)rounded);
    }
}
