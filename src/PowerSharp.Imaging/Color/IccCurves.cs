// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging;

/// <summary>
/// A tone curve of a profile (ICC.1:2022 sections 10.6 and 10.18; spec 14 FR-IMG-611): a <c>curv</c> (identity, gamma or table) or a
/// <c>para</c> of function type 0 to 4. Domain and range are [0, 1] and values are floats; powers use
/// <see cref="DeterministicMath.Pow(double, double)"/>, so the results are bit-identical on every platform.
/// </summary>
internal sealed class IccCurve
{
    /// <summary>The number of entries of <see cref="Tabulate"/>.</summary>
    internal const int TableSize = 4096;

    private readonly ushort[]? _table;
    private readonly double[] _parameters;
    private readonly int _function;

    private IccCurve(int function, double[] parameters, ushort[]? table)
    {
        _function = function;
        _parameters = parameters;
        _table = table;
    }

    /// <summary>Returns <c>Y = X^gamma</c>.</summary>
    internal static IccCurve FromGamma(double gamma)
    {
        return new IccCurve(0, [gamma], null);
    }

    /// <summary>Returns the curve of the entries of a <c>curv</c>: none is the identity, else two or more, evenly spaced over the domain.</summary>
    internal static IccCurve FromTable(ushort[] table)
    {
        return table.Length == 0 ? FromGamma(1) : new IccCurve(-1, [], table);
    }

    /// <summary>Returns a parametric curve of function type 0 to 4 with its parameters in the order g, a, b, c, d, e, f.</summary>
    internal static IccCurve FromParameters(int function, double[] parameters)
    {
        return new IccCurve(function, parameters, null);
    }

    /// <summary>Returns the value at <paramref name="x"/>, both clipped to [0, 1].</summary>
    internal float Evaluate(float x)
    {
        double input = x > 0 ? Math.Min(x, 1f) : 0;
        double y;
        if (_table is not null)
        {
            double position = input * (_table.Length - 1);
            int low = Math.Min((int)position, _table.Length - 2);
            y = (_table[low] + ((position - low) * (_table[low + 1] - _table[low]))) / 65535.0;
        }
        else
        {
            ReadOnlySpan<double> p = _parameters;
            y = _function switch
            {
                0 => DeterministicMath.Pow(input, p[0]),
                1 => input >= -p[2] / p[1] ? Power((p[1] * input) + p[2], p[0]) : 0,
                2 => input >= -p[2] / p[1] ? Power((p[1] * input) + p[2], p[0]) + p[3] : p[3],
                3 => input >= p[4] ? Power((p[1] * input) + p[2], p[0]) : p[3] * input,
                _ => input >= p[4] ? Power((p[1] * input) + p[2], p[0]) + p[5] : (p[3] * input) + p[6],
            };
        }

        return y > 0 ? (float)Math.Min(y, 1) : 0;
    }

    /// <summary>Returns the values at <c>i ÷ 4095</c>.</summary>
    internal float[] Tabulate()
    {
        float[] table = new float[TableSize];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = Evaluate(i / (float)(TableSize - 1));
        }

        return table;
    }

    // A negative base, which the specification leaves undefined, gives 0.
    private static double Power(double value, double exponent)
    {
        return DeterministicMath.Pow(Math.Max(value, 0), exponent);
    }
}
