// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;

namespace PowerSharp.Charts;

/// <summary>The percentages of the points of a pie, which PowerPoint shows as whole numbers with the sum of 100 (FR-CHR-082, as measured).</summary>
internal sealed class DataLabelShares
{
    private readonly double[] _values;
    private readonly double _sum;
    private double[]? _whole;

    /// <summary>Initializes the percentages of a series.</summary>
    /// <param name="series">The series.</param>
    public DataLabelShares(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        _values = new double[series.Values.PointCount];
        for (int i = 0; i < _values.Length; i++)
        {
            ChartValue value = series.Values.GetOrBlank(i);
            _values[i] = value.Kind == ChartValueKind.Number && double.IsFinite(value.Number) ? value.Number : 0;
            _sum = Math.Min(_sum + Math.Abs(_values[i]), double.MaxValue);
        }
    }

    /// <summary>Gets the share of a point, of which 1 is the whole.</summary>
    /// <param name="point">The point.</param>
    /// <param name="formatCode">The number format that the share is shown with.</param>
    public double Get(int point, string formatCode)
    {
        if (point < 0 || point >= _values.Length)
        {
            return 0;
        }

        return formatCode == "0%" ? (_whole ??= Complete())[point] : GetShare(point);
    }

    // The points with the largest rest get one percent more, those with the smallest one less. The first of equal ones comes first.
    private double[] Complete()
    {
        double[] whole = [.. Enumerable.Range(0, _values.Length).Select(GetShare)];
        if (_sum == 0)
        {
            return whole;
        }

        double[] rests = new double[whole.Length];
        double missing = 100;
        for (int i = 0; i < rests.Length; i++)
        {
            double percent = Math.Abs(_values[i]) <= double.MaxValue / 100 ? Math.Abs(_values[i]) * 100 / _sum : Math.Abs(whole[i]) * 100;
            double rounded = Math.Floor(percent + 0.5);
            rests[i] = percent - rounded;
            missing -= rounded;
        }

        double step = Math.Sign(missing);
        foreach (int i in Enumerable.Range(0, whole.Length).Where(i => _values[i] != 0).OrderByDescending(i => rests[i] * step).Take((int)Math.Abs(missing)))
        {
            whole[i] += step / 100;
        }

        return whole;
    }

    // The sign of a value stays; only the sum is one of absolute values.
    private double GetShare(int point)
    {
        return _sum > 0 ? _values[point] / _sum : 0;
    }
}
