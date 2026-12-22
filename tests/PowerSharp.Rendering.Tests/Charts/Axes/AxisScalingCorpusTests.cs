// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>Compares the scales with those that PowerPoint gave the same charts (TR-CHR-020). The head of the table describes it.</summary>
[TestClass]
public sealed class AxisScalingCorpusTests
{
    private const string Table = "tests/PowerSharp.Rendering.Tests/Charts/Axes/axis-scaling-powerpoint.tsv";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("fit")]
    [DataRow("check")]
    public void The_scales_are_those_of_PowerPoint(string part)
    {
        SortedDictionary<string, (int Hits, int Count)> rates = new(StringComparer.Ordinal);
        List<string> misses = [];
        foreach (string line in File.ReadLines(RepositoryFiles.Path(Table)))
        {
            string[] cells = line.Split('\t');
            if (cells[0] != part)
            {
                continue;
            }

            string actual = cells[1] == "date" ? DateScale(cells) : ValueScale(cells);
            bool isHit = Matches(cells[7], actual);
            (int hits, int count) = rates.GetValueOrDefault(cells[2]);
            rates[cells[2]] = (hits + (isHit ? 1 : 0), count + 1);
            if (!isHit)
            {
                misses.Add($"{string.Join(" | ", cells)} | but {actual}");
            }
        }

        int all = rates.Values.Sum(rate => rate.Count);
        int matched = rates.Values.Sum(rate => rate.Hits);
        TestContext.WriteLine($"{part}: {matched} of {all}; {string.Join(", ", rates.Select(rate => $"{rate.Key} {rate.Value.Hits}/{rate.Value.Count}"))}");
        misses.ForEach(TestContext.WriteLine);
        Assert.IsGreaterThan(500, all);
        Assert.IsGreaterThanOrEqualTo(0.95, (double)matched / all, string.Join('\n', misses));
    }

    private static string ValueScale(string[] cells)
    {
        string kind = cells[2];
        double size = Number(cells[4]);
        bool isHorizontal = kind is "coordinates-x" or "values-horizontal";
        AxisExtent extent = new(Number(cells[3]), size * 1.15, isHorizontal, size) { LabelWidth = value => Width(General(value)) * size };
        ReadOnlyMemory<double>[] series = [.. cells[6].Split(';').Select(values => (ReadOnlyMemory<double>)Numbers(values))];
        DataRange? data = kind.StartsWith("stacked", StringComparison.Ordinal) ? StackedRangeCalculator.Stacked(series, kind.EndsWith("bar", StringComparison.Ordinal))
            : kind.StartsWith("percent", StringComparison.Ordinal) ? StackedRangeCalculator.Percent(series, kind.EndsWith("bar", StringComparison.Ordinal))
            : DataRange.Of(series[0].Span);
        AxisScaleOptions options = Options(cells[5]);
        AxisScale scale = options.LogBase is null
            ? LinearAxisScaler.Scale(data, options, extent, AxisScalingParameters.Default, kind.StartsWith("coordinates", StringComparison.Ordinal) ? AxisRangeKind.Coordinates : kind.StartsWith("percent", StringComparison.Ordinal) ? AxisRangeKind.Shares : AxisRangeKind.Values)
            : LogAxisScaler.Scale(data, options, extent, AxisScalingParameters.Default);
        return string.Create(CultureInfo.InvariantCulture, $"{scale.Minimum} {scale.Maximum} {scale.MajorUnit} {scale.MinorUnit}");
    }

    private static string DateScale(string[] cells)
    {
        double size = Number(cells[4]);
        AxisScale scale = DateAxisScaler.Scale(Numbers(cells[6]), AxisScaleOptions.Automatic, new AxisExtent(Number(cells[3]), Number(cells[5]) * size, true, size), default, AxisScalingParameters.Default);
        return string.Create(CultureInfo.InvariantCulture, $"{scale.MajorUnit} {Letter(scale.MajorTimeUnit)} {Letter(scale.BaseTimeUnit)}");
    }

    private static char Letter(TimeUnit? unit)
    {
        return unit switch { TimeUnit.Days => 'd', TimeUnit.Months => 'm', TimeUnit.Years => 'y', _ => '-' };
    }

    private static AxisScaleOptions Options(string text)
    {
        AxisScaleOptions options = new();
        foreach (string item in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] pair = item.Split('=');
            double value = Number(pair[1]);
            options = pair[0] switch
            {
                "min" => options with { Minimum = value },
                "max" => options with { Maximum = value },
                "major" => options with { MajorUnit = value },
                "minor" => options with { MinorUnit = value },
                "log" => options with { LogBase = value },
                _ => throw new InvalidDataException(item),
            };
        }

        return options;
    }

    // Numbers agree to a thousand-millionth of the largest one: the table has 12 digits.
    private static bool Matches(string expected, string actual)
    {
        string[] left = expected.Split(' ');
        string[] right = actual.Split(' ');
        double tolerance = left.Max(cell => double.TryParse(cell, CultureInfo.InvariantCulture, out double value) ? Math.Abs(value) : 0) * 1e-9;
        for (int i = 0; i < left.Length; i++)
        {
            bool isNumber = double.TryParse(left[i], CultureInfo.InvariantCulture, out double value);
            if (isNumber ? !(Math.Abs(value - Number(right[i])) <= tolerance) : left[i] != right[i])
            {
                return false;
            }
        }

        return left.Length == right.Length;
    }

    // The number format General and the advance widths of Arial in em.
    private static string General(double value)
    {
        double size = Math.Abs(value);
        string format = size >= 1e11 || size is > 0 and < 1e-9 ? "0.#####E+00" : size >= 1e10 ? "0" : "0.##########";
        return (size is >= 1 and < 1e10 ? Math.Round(value, 9 - (int)Math.Log10(size)) : value).ToString(format, CultureInfo.InvariantCulture);
    }

    private static double Width(string text)
    {
        return text.Sum(letter => letter switch { '.' => 0.278, '-' => 0.333, 'E' => 0.667, '+' => 0.584, _ => 0.556 });
    }

    private static double[] Numbers(string text)
    {
        return [.. text.Split(' ').Select(Number)];
    }

    private static double Number(string text)
    {
        return double.Parse(text, CultureInfo.InvariantCulture);
    }
}
