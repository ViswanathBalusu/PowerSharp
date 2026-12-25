// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Benchmarks.Pdf;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Export.Pdf.Tests.Benchmarks;

/// <summary>
/// Runs the benchmarks of the PDF export once, so that they keep working (T27.25.01). With the environment variable <c>POWERSHARP_BENCHMARK</c> set it runs them at the sizes of
/// the budgets and writes each result, which the nightly gate (powersharp-reports benchmark-gate) compares with the previous night; times are never asserted. Nothing runs beside
/// them, because memory is measured for the whole process.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class PdfExportBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void PdfExport_IsMeasured()
    {
        PdfBenchmarkResult result = s_output is null ? PdfExportBenchmarks.Run(slides: 1, warmUps: 0, iterations: 1) : PdfExportBenchmarks.Run();
        Report($"Pdf {result}");
        Assert.IsGreaterThan(0, result.DeckBytes);
        Assert.IsGreaterThan(0, result.EncryptedBytes);
        Assert.IsGreaterThan(0, result.SlideAllocated);
    }

    // Inconclusive when the CJK font of the test set is not in the cache.
    [TestMethod]
    [Timeout(600_000)]
    public void CjkExport_IsMeasured()
    {
        PdfCjkResult result = s_output is null ? PdfExportBenchmarks.RunCjk(TestFonts.Options, warmUps: 0, iterations: 1) : PdfExportBenchmarks.RunCjk(TestFonts.Options);
        Report($"PdfCjk {result}");
        Assert.IsGreaterThan(0, result.Bytes);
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
