// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Text;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Embedding;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Benchmarks;

/// <summary>
/// Runs the benchmarks of layout and of the font pipeline, so that they keep working (T12.24.03, T12.24.04). With the environment variable
/// <c>POWERSHARP_BENCHMARK</c> set it runs them at the sizes of the budgets and writes each result; times are not asserted. The fonts are those of the
/// bundled test set, so that without the corpus the tests are inconclusive.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class TextLayoutBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void Layout_IsMeasured()
    {
        int runs = s_output is null ? 1 : 25;
        Report(LayoutBenchmarks.Slide(TestFonts.Provider, runs: runs));
        Report(LayoutBenchmarks.Autofit(TestFonts.Provider, runs: runs));
    }

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-LYT-005")]
    public void LayoutOfATypicalSlide_StaysWithinItsMemory()
    {
        BudgetResult result = LayoutBenchmarks.Slide(TestFonts.Provider, runs: 5);
        TestContext.WriteLine(result.ToString());
        Assert.IsLessThanOrEqualTo(result.BudgetBytes, result.Bytes, result.ToString());
    }

    [TestMethod]
    [Timeout(600_000)]
    public void FontPipeline_IsMeasured()
    {
        bool full = s_output is not null;
        byte[] small = TestFontFiles.Get("Noto Sans Arabic").ReadAllBytes();
        foreach (BudgetResult result in FontPipelineBenchmarks.Discovery(small, "Noto Sans Arabic", full ? 500 : 3, full ? 3 : 1))
        {
            Report(result);
        }

        FontFace cjk = FontFace.Load(TestFontFiles.Get("Noto Sans CJK SC").ReadAllBytes())[0];
        Report(FontPipelineBenchmarks.Subset(cjk, full ? 300 : 20, full ? 5 : 1));

        // 3,500 Han glyphs make about 1 MB of WOFF2; the MicroType Express input is made by the independent encoder of the tests.
        byte[] large = FontPipelineBenchmarks.SubsetProgram(cjk, full ? 3500 : 20);
        Report(FontPipelineBenchmarks.DecodeWoff2(EncodeWoff2(large), full ? 5 : 1));
        byte[] trueType = TestFontFiles.Get(full ? "Noto Sans" : "Noto Sans Hebrew").ReadAllBytes();
        Report(FontPipelineBenchmarks.DecodeMtx(MtxTestEncoder.Encode(trueType), full ? 5 : 1));

        Report(new BudgetResult("NFR-LYT-011 Unicode tables of PowerSharp.Text", 0, UnicodeTables.TableBytes, 0, 600 * 1024));

        // The tables of PowerSharp.Primitives are internal to it, and this assembly does not see them.
        object? primitives = typeof(FontOptions).Assembly.GetType("PowerSharp.Primitives.Unicode.CoreUnicodeData", throwOnError: true)!
            .GetField("TableBytes", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetRawConstantValue();
        Report(new BudgetResult("NFR-LYT-011 Unicode tables of PowerSharp.Primitives", 0, (int)primitives!, 0, 80 * 1024));
    }

    private static byte[] EncodeWoff2(byte[] sfnt)
    {
        return Woff2Codec.Encode(sfnt, new Woff2EncodeOptions { Quality = 5 });
    }

    private void Report(BudgetResult result)
    {
        TestContext.WriteLine(result.ToString());
        if (s_output is not null)
        {
            File.AppendAllText(s_output, result + "\n");
        }
    }
}
