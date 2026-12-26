// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// Adversarial inputs take time linear in their length (T04.13.03, FR-CORE-340): each input is parsed at 1, 10 and 100 KB and the time
/// grows at most 15 times per 10 times the size. Times under a floor count as the floor, so that the clock does not decide.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-340")]
public sealed class LinearTimeTests
{
    private const double FloorMilliseconds = 0.2;
    private const double Factor = 15;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("digits")]
    [DataRow("fraction digits")]
    [DataRow("escape prefixes")]
    [DataRow("escapes")]
    [DataRow("transform calls")]
    [DataRow("nested calls")]
    [DataRow("spaces")]
    public void AdversarialInput_GrowsLinearly(string kind)
    {
        double previous = 0;
        foreach (int size in (int[])[1_000, 10_000, 100_000])
        {
            string text = Input(kind, size);
            double time = Math.Max(Measure(text), FloorMilliseconds);

            if (previous > 0)
            {
                Assert.IsLessThanOrEqualTo(Factor * previous, time, $"{kind} at {size}: {time} ms after {previous} ms");
            }

            Assert.IsLessThan(1_000, time, kind);
            previous = time;
        }
    }

    private static string Input(string kind, int size)
    {
        static string Repeat(string part, int size)
        {
            return string.Concat(Enumerable.Repeat(part, (size / part.Length) + 1))[..size];
        }

        return kind switch
        {
            "digits" => Repeat("9", size),
            "fraction digits" => "0." + Repeat("3", size),
            "escape prefixes" => Repeat("_x", size),
            "escapes" => Repeat("_x0041_x005F", size),
            "transform calls" => "accent1" + Repeat(" tint(1%)", size),
            "nested calls" => "accent1 " + Repeat("tint(", size),
            _ => Repeat(" ", size) + "1",
        };
    }

    // The fastest of five runs, so that a pause of the runtime does not count.
    private static double Measure(string text)
    {
        double best = double.MaxValue;
        for (int run = 0; run < 5; run++)
        {
            long start = Stopwatch.GetTimestamp();
            _ = OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, ParseStrictness.Lenient);
            _ = OoxmlValues.ParseDouble(text);
            _ = OoxmlValues.ParseDecimal(text);
            _ = OoxmlValues.ParseUniversalMeasure(text, positiveOnly: false);
            _ = OoxmlValues.DecodeXstring(text);
            _ = Length.TryParse(text, null, out _);
            _ = Angle.TryParse(text, null, out _);
            _ = Ratio.TryParse(text, null, out _);
            _ = ColorText.TryParse(text, out _, out _);
            best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        return best;
    }
}
