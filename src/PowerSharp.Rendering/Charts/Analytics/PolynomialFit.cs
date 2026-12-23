// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// A polynomial of least squares (T17.18.02, FR-CHR-104). It is fitted with Householder QR on centered and scaled numbers, with plain additions and
/// multiplications in a fixed order, so that every platform gets the same digits.
/// </summary>
internal sealed class PolynomialFit
{
    // What a rounding error is compared with the largest number of its kind.
    private const double Noise = 1e-13;

    private readonly double[] _scaled;
    private readonly double _center;
    private readonly double _width;
    private readonly int _exponentX;
    private readonly int _exponentY;
    private readonly double _intercept;

    private PolynomialFit(double[] scaled, double center, double width, int exponentX, int exponentY, double intercept, double[] coefficients)
    {
        _scaled = scaled;
        _center = center;
        _width = width;
        _exponentX = exponentX;
        _exponentY = exponentY;
        _intercept = intercept;
        Coefficients = coefficients;
    }

    /// <summary>Gets the coefficients, that of the power 0 first. Those that are only rounding errors are 0.</summary>
    internal IReadOnlyList<double> Coefficients { get; }

    /// <summary>Fits a polynomial.</summary>
    /// <param name="x">The X values, all finite.</param>
    /// <param name="y">The Y values, as many and finite.</param>
    /// <param name="order">The order; with too few different X values it is lowered, as PowerPoint does.</param>
    /// <param name="intercept">The value at 0 that the polynomial must have, or <see langword="null"/>.</param>
    /// <returns>The fit, or <see langword="null"/> with fewer than two different X values.</returns>
    internal static PolynomialFit? Fit(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int order, double? intercept = null)
    {
        double[] distinct = [.. x.ToArray().Distinct()];
        if (x.Length != y.Length || distinct.Length < 2 || order < 1)
        {
            return null;
        }

        // Powers of two scale without rounding, and keep squares of very large and very small numbers in range.
        int exponentX = GetExponent(x, 0);
        int exponentY = GetExponent(y, intercept ?? 0);
        double[] a = Scale(x, exponentX);
        double[] b = Scale(y, exponentY);
        double fixedValue = Math.ScaleB(intercept ?? 0, -exponentY);
        order = Math.Min(order, intercept is null ? distinct.Length - 1 : distinct.Count(static value => value != 0));

        // A fixed value at 0 does not allow another center.
        double center = intercept is null ? Mean(a) : 0;
        double width = 0;
        for (int i = 0; i < a.Length; i++)
        {
            a[i] -= center;
            b[i] -= fixedValue;
            width = Math.Max(width, Math.Abs(a[i]));
        }

        for (int i = 0; i < a.Length; i++)
        {
            a[i] /= width;
        }

        // The second pass fits what the rounding of the first one left.
        int first = intercept is null ? 0 : 1;
        double[] scaled = Solve(a, b, first, order);
        double[] rest = new double[b.Length];
        for (int i = 0; i < b.Length; i++)
        {
            rest[i] = b[i] - Evaluate(scaled, a[i]);
        }

        double[] correction = Solve(a, rest, first, order);
        double largest = 0;
        for (int i = 0; i < scaled.Length; i++)
        {
            scaled[i] += correction[i];
            largest = Math.Max(largest, Math.Abs(scaled[i]));
        }

        for (int i = 0; i < scaled.Length; i++)
        {
            scaled[i] = Math.Abs(scaled[i]) < Noise * largest ? 0 : scaled[i];
        }

        double[] coefficients = Expand(scaled, center, width);
        double reach = Math.Abs(center) + width;
        double power = 1;
        double limit = 10 * Noise * MaxMagnitude(y, exponentY);
        for (int i = 0; i < coefficients.Length; i++)
        {
            coefficients[i] = Math.Abs(coefficients[i]) * power < limit ? 0 : Math.ScaleB(coefficients[i], exponentY - (i * exponentX));
            power *= reach;
        }

        coefficients[0] = intercept ?? coefficients[0];
        return coefficients.All(double.IsFinite) ? new PolynomialFit(scaled, center, width, exponentX, exponentY, fixedValue, coefficients) : null;
    }

    /// <summary>Gets the value at a place. It is more exact than the sum of the powers, whose terms may be much larger than the result.</summary>
    internal double Evaluate(double x)
    {
        return Math.ScaleB(Evaluate(_scaled, (Math.ScaleB(x, -_exponentX) - _center) / _width) + _intercept, _exponentY);
    }

    private static double Evaluate(double[] coefficients, double x)
    {
        double value = 0;
        for (int i = coefficients.Length - 1; i >= 0; i--)
        {
            value = (value * x) + coefficients[i];
        }

        return value;
    }

    private static int GetExponent(ReadOnlySpan<double> values, double other)
    {
        double largest = Math.Abs(other);
        foreach (double value in values)
        {
            largest = Math.Max(largest, Math.Abs(value));
        }

        return largest > 0 ? Math.ILogB(largest) : 0;
    }

    private static double MaxMagnitude(ReadOnlySpan<double> values, int exponent)
    {
        double largest = 0;
        foreach (double value in values)
        {
            largest = Math.Max(largest, Math.Abs(Math.ScaleB(value, -exponent)));
        }

        return largest;
    }

    private static double[] Scale(ReadOnlySpan<double> values, int exponent)
    {
        double[] scaled = new double[values.Length];
        for (int i = 0; i < scaled.Length; i++)
        {
            scaled[i] = Math.ScaleB(values[i], -exponent);
        }

        return scaled;
    }

    private static double Mean(double[] values)
    {
        double sum = 0;
        foreach (double value in values)
        {
            sum += value;
        }

        return sum / values.Length;
    }

    // Gets the coefficients of the powers of X from those of the powers of (X - center) / width.
    private static double[] Expand(double[] scaled, double center, double width)
    {
        double[] result = new double[scaled.Length];
        for (int i = scaled.Length - 1; i >= 0; i--)
        {
            for (int j = result.Length - 1; j >= 0; j--)
            {
                result[j] = ((j > 0 ? result[j - 1] : 0) - (result[j] * center)) / width;
            }

            result[0] += scaled[i];
        }

        return result;
    }

    // Least squares of the powers from the first to the order, by Householder reflections.
    private static double[] Solve(double[] x, double[] y, int first, int order)
    {
        int rows = x.Length;
        int columns = order - first + 1;
        double[][] matrix = new double[columns][];
        for (int column = 0; column < columns; column++)
        {
            matrix[column] = new double[rows];
            for (int row = 0; row < rows; row++)
            {
                double power = 1;
                for (int i = 0; i < column + first; i++)
                {
                    power *= x[row];
                }

                matrix[column][row] = power;
            }
        }

        double[] right = [.. y];
        double[] diagonal = new double[columns];
        for (int column = 0; column < columns; column++)
        {
            double[] reflector = matrix[column];
            double norm = 0;
            for (int row = column; row < rows; row++)
            {
                norm += reflector[row] * reflector[row];
            }

            norm = Math.Sqrt(norm);
            if (norm == 0 || column >= rows)
            {
                continue;
            }

            double alpha = reflector[column] > 0 ? -norm : norm;
            diagonal[column] = alpha;
            reflector[column] -= alpha;
            double length = 0;
            for (int row = column; row < rows; row++)
            {
                length += reflector[row] * reflector[row];
            }

            for (int other = column + 1; other < columns; other++)
            {
                Reflect(reflector, matrix[other], column, length);
            }

            Reflect(reflector, right, column, length);
        }

        double[] result = new double[order + 1];
        for (int column = columns - 1; column >= 0; column--)
        {
            double sum = column < rows ? right[column] : 0;
            for (int other = column + 1; other < columns; other++)
            {
                sum -= matrix[other][column] * result[other + first];
            }

            result[column + first] = diagonal[column] != 0 ? sum / diagonal[column] : 0;
        }

        return result;
    }

    private static void Reflect(double[] reflector, double[] target, int start, double length)
    {
        double product = 0;
        for (int row = start; row < target.Length; row++)
        {
            product += reflector[row] * target[row];
        }

        double factor = 2 * product / length;
        for (int row = start; row < target.Length; row++)
        {
            target[row] -= factor * reflector[row];
        }
    }
}
