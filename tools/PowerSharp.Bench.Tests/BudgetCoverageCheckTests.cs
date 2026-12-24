// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class BudgetCoverageCheckTests
{
    private const string Specification = """
        ## 4. Functional requirements
        | NFR-NFR-999 | Not a budget. | P0 | M2 | B |
        ## 9. Non-functional requirements
        | ID | Requirement | Pri | MS | Verify |
        | NFR-NFR-001 | Measured. | P1 | M7 | B |
        | NFR-NFR-002 | Not measured. | P1 | M7 | B |
        | NFR-NFR-003 | Reviewed by hand. | P1 | M7 | M |
        ## 10. Open questions
        | NFR-NFR-004 | Outside. | P1 | M7 | B |
        """;

    [TestMethod]
    public void Unmeasured_ListsTheBudgetWithoutABenchmark()
    {
        FakeClock clock = new();

        IReadOnlyList<string> missing = BudgetCoverageCheck.Unmeasured(Specification, [new FakeBenchmark(clock, _ => 1).Descriptor]);

        CollectionAssert.AreEqual(new[] { "NFR-NFR-002" }, missing.ToArray());
    }

    [TestMethod]
    public void Catalog_FiltersByEveryField()
    {
        FakeClock clock = new();
        FakeBenchmark large = new(clock, _ => 1, "z.large") { Descriptor = new("z.large", "load", "L", "i", "h", ["NFR-NFR-003"]) { Tags = ["slow"] } };
        BenchmarkCatalog catalog = new([large, new FakeBenchmark(clock, _ => 1, "a.small")]);

        Assert.HasCount(2, catalog.Select(new BenchmarkFilter()));
        Assert.HasCount(1, catalog.Select(new BenchmarkFilter(), quick: true));
        Assert.AreSame(large, catalog.Select(new BenchmarkFilter { Categories = ["load"] })[0]);
        Assert.AreSame(large, catalog.Select(new BenchmarkFilter { Tags = ["slow"] })[0]);
        Assert.AreSame(large, catalog.Select(new BenchmarkFilter { SizeClasses = ["l"] })[0]);
        Assert.AreSame(large, catalog.Select(new BenchmarkFilter { Budgets = ["NFR-NFR-003"] })[0]);
        Assert.IsEmpty(catalog.Select(new BenchmarkFilter { Ids = ["a.small"], Categories = ["load"] }));
    }

    [TestMethod]
    public void Run_AfterTheDeadline_SkipsAndSaysSo()
    {
        FakeClock clock = new();
        RunnerOptions options = new() { Clock = clock, IterationTime = TimeSpan.Zero, MinWarmupTime = TimeSpan.Zero, MinMeasureTime = TimeSpan.Zero };
        BenchmarkRunner runner = new(options, () => Fake.Environment);
        IBenchmark[] benchmarks = [new FakeBenchmark(clock, _ => 1, "a"), new FakeBenchmark(clock, _ => 1, "b")];

        CatalogRun run = BenchmarkCatalog.Run(benchmarks, runner, TimeSpan.FromSeconds(1), clock);

        Assert.AreEqual("a", run.Run.Results.Single().Id);
        CollectionAssert.AreEqual(new[] { "b" }, run.Skipped.ToArray());
        Assert.AreEqual(TimeSpan.FromSeconds(5), BenchmarkCatalog.Quick(new RunnerOptions()).MinWarmupTime);
    }
}
