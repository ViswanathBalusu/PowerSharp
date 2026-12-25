// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Formatting 100,000 values with a number code and a date code (NFR-CHM-005).</summary>
public static class NumberFormatBenchmarks
{
    /// <summary>Measures.</summary>
    /// <returns>Milliseconds for the number code and for the date code.</returns>
    public static (double Number, double Date) Measure()
    {
        return (Time("0.00"), Time("yyyy-mm-dd"));
    }

    private static double Time(string code)
    {
        var format = NumberFormatCode.Parse(code);
        return ChartBenchmarkDecks.Median(5, () =>
        {
            Span<char> text = stackalloc char[64];
            for (int i = 0; i < 100_000; i++)
            {
                if (!NumberFormatter.TryFormat(45_000 + (i % 1000) + 0.25, format, NumberFormatContext.Default, text, out _))
                {
                    throw new InvalidOperationException("A value was not formatted.");
                }
            }
        });
    }
}
