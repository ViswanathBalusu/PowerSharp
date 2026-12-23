// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Benchmarks.Svg;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Benchmarks;

/// <summary>
/// Runs the benchmarks of the SVG and EMF export once, so that they keep working (T29.17.01). With the environment variable <c>POWERSHARP_BENCHMARK</c>
/// set it runs them at the sizes of the budgets and writes each result, which the nightly gate (powersharp-reports benchmark-gate) compares with the previous night; times are never asserted.
/// Nothing runs beside them, because memory is measured for the whole process.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class PageExportBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void SvgAndEmfExports_AreMeasured()
    {
        PageExportResult svg = s_output is null ? SvgExportBenchmarks.Run(slides: 1, warmUps: 0) : SvgExportBenchmarks.Run();
        PageExportResult emf = s_output is null ? EmfExportBenchmarks.Run(slides: 1, warmUps: 0) : EmfExportBenchmarks.Run();
        Report($"Svg {svg}");
        Report($"Emf {emf}");
        Assert.IsGreaterThan(0, svg.SlideBytes);
        Assert.IsGreaterThan(0, emf.SlideBytes);
        Assert.IsGreaterThan(0, svg.SlideAllocated);
        Assert.IsGreaterThan(0, emf.DeckAllocated);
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
