// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Themes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Benchmarks;

/// <summary>
/// Runs the document model and theme benchmarks on small decks, so that they keep working (T07.26.01 to 03, T08.13.01). With the environment variable
/// <c>POWERSHARP_BENCHMARK</c> set it runs them at the sizes of the budgets and writes each result; times are never asserted, because the load of the test machine is unknown.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DocumentModelBenchmarkTests
{
    private static readonly bool s_full = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK") is not null;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void EveryBenchmark_RunsAndReportsItsResult()
    {
        BudgetResult[] results = s_full
            ?
            [
                SlideEditingBenchmarks.Create(), SlideEditingBenchmarks.Move(), SlideEditingBenchmarks.Remove(), PlaceholderAndImportBenchmarks.Chains(), PlaceholderAndImportBenchmarks.Clone(),
                PlaceholderAndImportBenchmarks.Import(), ModelMemoryBenchmarks.EmptySlide(), ModelMemoryBenchmarks.TextDeck(), ThemeBenchmarks.CachedLookup(), ThemeBenchmarks.Compose(),
                ThemeBenchmarks.ResolveColors(), ThemeBenchmarks.Parse(), ThemeBenchmarks.Apply(),
            ]
            :
            [
                SlideEditingBenchmarks.Create(8, 1), SlideEditingBenchmarks.Move(8, 1), SlideEditingBenchmarks.Remove(8, 1), PlaceholderAndImportBenchmarks.Chains(8, 1), PlaceholderAndImportBenchmarks.Clone(5, 1),
                PlaceholderAndImportBenchmarks.Import(4, 1), ModelMemoryBenchmarks.EmptySlide(8), ModelMemoryBenchmarks.TextDeck(4), ThemeBenchmarks.CachedLookup(10), ThemeBenchmarks.Compose(1),
                ThemeBenchmarks.ResolveColors(10), ThemeBenchmarks.Parse(1), ThemeBenchmarks.Apply(4, 1),
            ];

        foreach (BudgetResult result in results)
        {
            TestContext.WriteLine(result.ToString());
            if (s_full)
            {
                File.AppendAllText(Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK")!, result + "\n");
            }
        }

        Assert.HasCount(13, results);
    }
}
