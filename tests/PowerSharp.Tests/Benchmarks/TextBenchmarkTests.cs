// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Benchmarks.Text;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Benchmarks;

/// <summary>
/// Runs the benchmarks of text once, so that they keep working (T11.26.01 and T11.26.03). With the environment variable <c>POWERSHARP_BENCHMARK</c>
/// set it runs them at the sizes of the budgets and writes each result, as <see cref="DocumentModelBenchmarkTests"/> does; times are never asserted.
/// Nothing runs beside them, because memory is measured for the whole process.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class TextBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void EffectiveValues_AreMeasured()
    {
        EffectiveTextResult result = s_output is null ? EffectiveTextBenchmarks.Measure(warmup: 0, iterations: 1) : EffectiveTextBenchmarks.Measure();
        Report($"{result}");
        Assert.AreEqual(20_000, result.Runs);
    }

    [TestMethod]
    [Timeout(600_000)]
    public void TextMemory_IsMeasured()
    {
        TextMemoryResult result = TextMemoryBenchmarks.Measure();
        Report($"{result}");
        Assert.IsTrue(result.WithinBudget, result.ToString());
    }

    [TestMethod]
    [Timeout(600_000)]
    public void SearchAndReading_AreMeasured()
    {
        TextSearchResult search = s_output is null ? TextSearchBenchmarks.Measure(paragraphs: 1_000, iterations: 1) : TextSearchBenchmarks.Measure();
        TextReaderResult reader = TextReaderBenchmarks.Measure(s_output is null ? 1 : 9);
        Report($"{search}");
        Report($"{reader}");
        Assert.IsGreaterThan(0, reader.SlideBytes);
    }

    private void Report(FormattableString result)
    {
        string text = result.ToString(CultureInfo.InvariantCulture);
        TestContext.WriteLine(text);
        if (s_output is not null)
        {
            File.AppendAllText(s_output, text + "\n");
        }
    }
}
