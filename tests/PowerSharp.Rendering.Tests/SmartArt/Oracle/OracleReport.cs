// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Rendering.Tests.SmartArt.Oracle;

/// <summary>What a comparison found: each difference that is not within the tolerances, and the largest that is.</summary>
/// <param name="frameSize">The larger dimension of the frame.</param>
internal sealed class OracleReport(double frameSize)
{
    private readonly List<string> _differences = [];

    public IReadOnlyList<string> Differences => _differences;

    public bool Passes => _differences.Count == 0;

    /// <summary>Gets the largest distance of two edges as a part of the frame.</summary>
    public double LargestShift { get; private set; }

    /// <summary>Gets the largest difference of two font sizes in points.</summary>
    public double LargestFontDifference { get; private set; }

    public void CheckBounds(string shape, string edge, double expected, double actual)
    {
        double shift = Math.Abs(expected - actual) / frameSize;
        LargestShift = Math.Max(LargestShift, shift);
        if (!(shift <= LayoutOracle.BoundsTolerance))
        {
            Add(shape, edge, Math.Round(expected), Math.Round(actual));
        }
    }

    public void CheckFont(string shape, string what, double? expected, double? actual)
    {
        double difference = expected is { } one && actual is { } other ? Math.Abs(one - other) : expected == actual ? 0 : double.PositiveInfinity;
        LargestFontDifference = Math.Max(LargestFontDifference, difference);
        if (difference > LayoutOracle.FontTolerance)
        {
            Add(shape, what, expected, actual);
        }
    }

    public void Add(string? shape, string what, object? expected, object? actual)
    {
        _differences.Add(string.Create(CultureInfo.InvariantCulture, $"{shape ?? "drawing"}: {what} is {actual ?? "missing"} and should be {expected ?? "missing"}"));
    }

    public override string ToString()
    {
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{_differences.Count} differences, largest shift {LargestShift:P2}, largest font difference {LargestFontDifference} pt");
        foreach (string difference in _differences)
        {
            _ = text.AppendLine().Append(difference);
        }

        return text.ToString();
    }
}
