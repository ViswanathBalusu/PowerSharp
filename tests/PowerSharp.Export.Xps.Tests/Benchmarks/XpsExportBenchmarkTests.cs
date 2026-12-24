// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Benchmarks.Xps;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Benchmarks;

/// <summary>
/// Runs the benchmark of the XPS export once, so that it keeps working (T28.13.01). With the environment variable <c>POWERSHARP_BENCHMARK</c> set it runs it with the 50-slide
/// deck and writes the result, which the nightly gate (powersharp-reports benchmark-gate) compares with the previous night; times are never asserted.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class XpsExportBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void XpsExport_IsMeasured()
    {
        bool full = s_output is not null;
        using Presentation deck = BenchmarkDeck.Create(full ? 50 : 1, seed: 1);
        XpsExportMeasurement result = full ? XpsExportBenchmarks.Measure(deck) : XpsExportBenchmarks.Measure(deck, warmup: 0, iterations: 1);
        string text = string.Create(CultureInfo.InvariantCulture, $"Xps {result}");
        TestContext.WriteLine(text);
        if (s_output is not null)
        {
            File.AppendAllText(s_output, text + "\n");
        }

        Assert.IsGreaterThan(0, result.XpsBytes);
        Assert.IsGreaterThan(0, result.PdfBytes);
    }
}
