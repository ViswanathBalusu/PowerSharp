// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Color;

/// <summary>A color or a white point in CIE 1931 XYZ.</summary>
/// <param name="X">X.</param>
/// <param name="Y">Y.</param>
/// <param name="Z">Z.</param>
internal readonly record struct CieXyz(double X, double Y, double Z);

/// <summary>Converts XYZ under a white point to sRGB: Bradford adaptation to D65, the matrix of IEC 61966-2-1 and its transfer function (spec 31 section 6.3).</summary>
internal sealed class CieAdaptation
{
    // The white of the matrix below.
    private static readonly CieXyz s_d65 = new(0.95047, 1, 1.08883);

    private readonly double _long;
    private readonly double _medium;
    private readonly double _short;

    /// <summary>Initializes the adaptation.</summary>
    /// <param name="white">The white point of the source.</param>
    public CieAdaptation(CieXyz white)
    {
        CieXyz from = ToCone(white);
        CieXyz to = ToCone(s_d65);
        _long = to.X / from.X;
        _medium = to.Y / from.Y;
        _short = to.Z / from.Z;
    }

    /// <summary>Tells whether a white point can be adapted: Y is 1, and the response of every cone is positive.</summary>
    /// <param name="white">The white point.</param>
    /// <returns>Whether it can.</returns>
    public static bool IsValid(CieXyz white)
    {
        CieXyz cone = ToCone(white);
        return white is { X: > 0 and < 10, Y: 1, Z: > 0 and < 10 } && cone is { X: > 0.01, Y: > 0.01, Z: > 0.01 };
    }

    /// <summary>Converts a color.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The color in sRGB.</returns>
    public PdfRgb ToRgb(CieXyz color)
    {
        CieXyz cone = ToCone(color);
        double l = cone.X * _long;
        double m = cone.Y * _medium;
        double s = cone.Z * _short;

        // The inverse of the Bradford matrix.
        double x = (0.9869929 * l) - (0.1470543 * m) + (0.1599627 * s);
        double y = (0.4323053 * l) + (0.5183603 * m) + (0.0492912 * s);
        double z = (-0.0085287 * l) + (0.0400428 * m) + (0.9684867 * s);
        return PdfRgb.From(
            Encode((3.2404542 * x) - (1.5371385 * y) - (0.4985314 * z)),
            Encode((-0.9692660 * x) + (1.8760108 * y) + (0.0415560 * z)),
            Encode((0.0556434 * x) - (0.2040259 * y) + (1.0572252 * z)));
    }

    private static CieXyz ToCone(CieXyz color)
    {
        return new CieXyz(
            (0.8951 * color.X) + (0.2664 * color.Y) - (0.1614 * color.Z),
            (-0.7502 * color.X) + (1.7135 * color.Y) + (0.0367 * color.Z),
            (0.0389 * color.X) - (0.0685 * color.Y) + (1.0296 * color.Z));
    }

    private static double Encode(double linear)
    {
        return linear <= 0.0031308 ? 12.92 * linear : (1.055 * DeterministicMath.Pow(linear, 1 / 2.4)) - 0.055;
    }
}

/// <summary>CalGray (ISO 32000-2 section 8.6.5.2). The black point changes no color, as the standard gives no formula with it.</summary>
/// <param name="white">The white point.</param>
/// <param name="gamma">The exponent.</param>
internal sealed class CalGraySpace(CieXyz white, double gamma) : PdfColorSpace
{
    private readonly CieAdaptation _adaptation = new(white);

    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.CalGray;

    /// <inheritdoc />
    public override int Components => 1;

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        double luminance = DeterministicMath.Pow(components[0], gamma);
        return _adaptation.ToRgb(new CieXyz(white.X * luminance, white.Y * luminance, white.Z * luminance));
    }
}

/// <summary>CalRGB (section 8.6.5.3).</summary>
/// <param name="white">The white point.</param>
/// <param name="gamma">The exponents of the three components.</param>
/// <param name="matrix">The nine numbers of <c>/Matrix</c>: XA YA ZA XB YB ZB XC YC ZC.</param>
internal sealed class CalRgbSpace(CieXyz white, IReadOnlyList<double> gamma, IReadOnlyList<double> matrix) : PdfColorSpace
{
    private readonly CieAdaptation _adaptation = new(white);

    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.CalRgb;

    /// <inheritdoc />
    public override int Components => 3;

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        double a = DeterministicMath.Pow(components[0], gamma[0]);
        double b = DeterministicMath.Pow(components[1], gamma[1]);
        double c = DeterministicMath.Pow(components[2], gamma[2]);
        return _adaptation.ToRgb(new CieXyz(
            (matrix[0] * a) + (matrix[3] * b) + (matrix[6] * c),
            (matrix[1] * a) + (matrix[4] * b) + (matrix[7] * c),
            (matrix[2] * a) + (matrix[5] * b) + (matrix[8] * c)));
    }
}

/// <summary>Lab (section 8.6.5.4).</summary>
/// <param name="white">The white point.</param>
/// <param name="range">The four numbers of <c>/Range</c>: the ranges of a* and b*.</param>
internal sealed class LabSpace(CieXyz white, IReadOnlyList<double> range) : PdfColorSpace
{
    private const double Knee = 6.0 / 29;

    private readonly CieAdaptation _adaptation = new(white);

    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.Lab;

    /// <inheritdoc />
    public override int Components => 3;

    /// <inheritdoc />
    public override (double Low, double High) RangeOf(int component)
    {
        return component switch
        {
            0 => (0, 100),
            1 => (range[0], range[1]),
            _ => (range[2], range[3]),
        };
    }

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        double m = (components[0] + 16) / 116;
        return _adaptation.ToRgb(new CieXyz(
            white.X * Decode(m + (components[1] / 500)), white.Y * Decode(m), white.Z * Decode(m - (components[2] / 200))));
    }

    private static double Decode(double value)
    {
        return value >= Knee ? value * value * value : 108.0 / 841 * (value - (4.0 / 29));
    }
}

/// <summary>Reads the dictionaries of the CIE-based spaces.</summary>
internal static class CieSpaces
{
    private static readonly double[] s_gamma = [1, 1, 1];
    private static readonly double[] s_matrix = [1, 0, 0, 0, 1, 0, 0, 0, 1];
    private static readonly double[] s_range = [-100, 100, -100, 100];

    /// <summary>Reads a space.</summary>
    /// <param name="kind">The family.</param>
    /// <param name="dictionary">The dictionary of the space.</param>
    /// <param name="resolve">Resolves references.</param>
    /// <returns>The space, or <see langword="null"/> when the white point, which is required, or another entry is not valid.</returns>
    public static PdfColorSpace? Read(PdfColorSpaceKind kind, PdfDictionary dictionary, Func<PdfObject?, PdfObject> resolve)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(resolve);
        if (!TryRead("WhitePoint"u8, null, 3, out double[] point))
        {
            return null;
        }

        var white = new CieXyz(point[0], point[1], point[2]);
        if (!CieAdaptation.IsValid(white))
        {
            return null;
        }

        switch (kind)
        {
            case PdfColorSpaceKind.CalGray:
                double exponent = resolve(dictionary.Get("Gamma"u8)).AsNumber() ?? 1;
                return exponent > 0 ? new CalGraySpace(white, exponent) : null;

            case PdfColorSpaceKind.CalRgb:
                return TryRead("Gamma"u8, s_gamma, 3, out double[] gamma) && Array.TrueForAll(gamma, static value => value > 0) && TryRead("Matrix"u8, s_matrix, 9, out double[] matrix)
                    ? new CalRgbSpace(white, gamma, matrix)
                    : null;

            default:
                return TryRead("Range"u8, s_range, 4, out double[] range) && range[0] <= range[1] && range[2] <= range[3] ? new LabSpace(white, range) : null;
        }

        bool TryRead(ReadOnlySpan<byte> key, double[]? fallback, int count, out double[] values)
        {
            PdfObject value = resolve(dictionary.Get(key));
            values = value.IsNull ? fallback ?? [] : PdfNumbers.Read(value, resolve) ?? [];
            return values.Length == count;
        }
    }
}
