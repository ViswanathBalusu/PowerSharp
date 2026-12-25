// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.Animation;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// The memory of animations (T20.29.01, NFR-ANI-001 to 003). Allocations are the same on every machine, so they are asserted; times are only reported by the nightly benchmarks.
/// </summary>
/// <remarks>
/// A timing is read from the bytes of its XML (<c>TimingDocument</c>) and a changed one is written from them (<c>TimingPatch</c>); a tree of XML elements for the slide of the budgets alone takes more than the budgets.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[DoNotParallelize]
public sealed class TimingBudgetSmokeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TheSlideOfTheBudgets_HasAboutTwoThousandNodes()
    {
        using Presentation deck = AnimationBenchmarkDeck.Create(200);

        Assert.HasCount(200, deck.Slides[0].Timing!.MainSequence.Effects);
        Assert.IsInRange(1500, 2500, AnimationBenchmarkDeck.CountNodes(deck));
    }

    [TestMethod]
    [Requirement("NFR-ANI-001")]
    public void Read_StaysWithinItsMemory()
    {
        BudgetResult result = TimingReadWriteBenchmarks.Read(runs: 2);
        AssertBytes(result, result.BudgetBytes);
    }

    [TestMethod]
    [Requirement("NFR-ANI-002")]
    public void Write_StaysWithinItsMemory()
    {
        BudgetResult result = TimingReadWriteBenchmarks.Write(runs: 2);
        AssertBytes(result, result.BudgetBytes);
    }

    [TestMethod]
    [Requirement("NFR-ANI-003")]
    public void Evaluate_StaysWithinItsMemory()
    {
        BudgetResult result = TimelineBenchmarks.Evaluate(runs: 2);
        AssertBytes(result, result.BudgetBytes);
    }

    private void AssertBytes(BudgetResult result, long limit)
    {
        TestContext.WriteLine(result.ToString());
        Assert.IsLessThanOrEqualTo(limit, result.Bytes);
    }
}
