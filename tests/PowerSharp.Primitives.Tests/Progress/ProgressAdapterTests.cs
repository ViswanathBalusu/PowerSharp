// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Progress;

/// <summary>
/// Tests of <see cref="ProgressAdapters.FromPercent"/> (T05.03.06, FR-DIA-216): the mapping of fractions to percentages, the
/// range and monotonic guarantees, exception propagation, and a complete operation through a <see cref="ProgressReporter"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-216")]
public sealed class ProgressAdapterTests
{
    private static readonly TimeSpan s_interval = TimeSpan.FromMilliseconds(50);

    private static ProgressInfo At(double fraction)
    {
        return new ProgressInfo(ProgressPhase.Reading, fraction, 0, null, ProgressUnit.Parts);
    }

    private static void AssertSequence(List<double> actual, params double[] expected)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static void ReportAll(IProgress<ProgressInfo> progress, params double[] fractions)
    {
        foreach (double fraction in fractions)
        {
            progress.Report(At(fraction));
        }
    }

    private static List<double> Collect(Action<IProgress<ProgressInfo>> run)
    {
        List<double> percentages = [];
        run(ProgressAdapters.FromPercent(percentages.Add));
        return percentages;
    }

    // ---- Mapping ----

    [TestMethod]
    [DataRow(0.0, 0.0)]
    [DataRow(0.25, 25.0)]
    [DataRow(0.5, 50.0)]
    [DataRow(0.9, 90.0)]
    [DataRow(1.0, 100.0)]
    public void Report_Fraction_IsForwardedAsPercentage(double fraction, double expected)
    {
        List<double> percentages = Collect(progress => progress.Report(At(fraction)));

        AssertSequence(percentages, expected);
    }

    [TestMethod]
    public void Report_FractionWithFractionalPercentage_IsNotRounded()
    {
        List<double> percentages = Collect(progress => progress.Report(At(0.125)));

        AssertSequence(percentages, 12.5);
    }

    [TestMethod]
    public void Report_EveryReport_CallsTheCallbackOnceInOrder()
    {
        List<double> percentages = Collect(progress =>
        {
            ReportAll(progress, 0.0, 0.1, 0.1, 0.4, 1.0);
        });

        AssertSequence(percentages, 0.0, 10.0, 10.0, 40.0, 100.0);
    }

    // ---- Range and monotonic guarantees ----

    [TestMethod]
    public void Report_FractionBelowZeroOrAboveOne_IsClampedIntoTheRange()
    {
        List<double> percentages = Collect(progress =>
        {
            progress.Report(At(-0.5));
            progress.Report(At(1.5));
            progress.Report(At(double.PositiveInfinity));
        });

        AssertSequence(percentages, 0.0, 100.0, 100.0);
    }

    [TestMethod]
    public void Report_NaNFraction_CountsAsNoProgress()
    {
        List<double> percentages = Collect(progress =>
        {
            progress.Report(At(0.3));
            progress.Report(At(double.NaN));
            progress.Report(At(0.6));
        });

        AssertSequence(percentages, 30.0, 30.0, 60.0);
    }

    [TestMethod]
    public void Report_NaNFractionFirst_StartsAtZero()
    {
        List<double> percentages = Collect(progress => progress.Report(At(double.NaN)));

        AssertSequence(percentages, 0.0);
    }

    [TestMethod]
    public void Report_FractionThatDecreases_IsHeldAtTheHighestPercentage()
    {
        List<double> percentages = Collect(progress =>
        {
            progress.Report(At(0.2));
            progress.Report(At(0.8));
            progress.Report(At(0.5));
            progress.Report(At(0.0));
            progress.Report(At(0.9));
        });

        AssertSequence(percentages, 20.0, 80.0, 80.0, 80.0, 90.0);
    }

    [TestMethod]
    public void Report_ManyFractions_NeverLeavesTheRangeOrDecreases()
    {
        var random = new Random(216);
        List<double> percentages = Collect(progress =>
        {
            for (int i = 0; i < 500; i++)
            {
                progress.Report(At((random.NextDouble() * 1.4) - 0.2));
            }
        });

        Assert.HasCount(500, percentages);
        for (int i = 0; i < percentages.Count; i++)
        {
            Assert.IsTrue(percentages[i] >= 0 && percentages[i] <= 100, $"percentage {i} is {percentages[i].ToString(CultureInfo.InvariantCulture)}");
            if (i > 0)
            {
                Assert.IsTrue(percentages[i] >= percentages[i - 1], $"percentage {i} decreased");
            }
        }
    }

    [TestMethod]
    public void FromPercent_TwoHandlers_KeepTheirOwnState()
    {
        List<double> first = [];
        List<double> second = [];
        IProgress<ProgressInfo> a = ProgressAdapters.FromPercent(first.Add);
        IProgress<ProgressInfo> b = ProgressAdapters.FromPercent(second.Add);

        a.Report(At(0.9));
        b.Report(At(0.1));

        AssertSequence(first, 90.0);
        AssertSequence(second, 10.0);
    }

    [TestMethod]
    public void Report_FromManyThreads_DeliversNonDecreasingPercentages()
    {
        List<double> percentages = [];
        IProgress<ProgressInfo> progress = ProgressAdapters.FromPercent(percentages.Add);

        Parallel.For(0, 8, worker =>
        {
            for (int i = 0; i < 250; i++)
            {
                progress.Report(At(((worker * 250) + i) / 2000.0));
            }
        });

        Assert.HasCount(2000, percentages);
        for (int i = 1; i < percentages.Count; i++)
        {
            Assert.IsTrue(percentages[i] >= percentages[i - 1], $"percentage {i} decreased");
        }
    }

    // ---- Arguments and exceptions ----

    [TestMethod]
    public void FromPercent_NullCallback_Throws()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => ProgressAdapters.FromPercent(null!));

        Assert.AreEqual("percentCallback", exception.ParamName);
    }

    [TestMethod]
    public void Report_CallbackThatThrows_PropagatesAndKeepsThePercentage()
    {
        int calls = 0;
        List<double> seen = [];
        IProgress<ProgressInfo> progress = ProgressAdapters.FromPercent(percent =>
        {
            calls++;
            if (calls == 2)
            {
                throw new InvalidOperationException("The handler failed.");
            }

            seen.Add(percent);
        });

        progress.Report(At(0.2));
        Assert.Throws<InvalidOperationException>(() => progress.Report(At(0.7)));
        progress.Report(At(0.4));

        // The failed call had already advanced the adapter, so a later lower fraction is held at 70, not 40.
        AssertSequence(seen, 20.0, 70.0);
    }

    // ---- With a reporter (FR-DIA-211) ----

    [TestMethod]
    public void WithReporter_ANestedOperation_IsMonotonicFromZeroToOneHundred()
    {
        var clock = new TestClock();
        List<double> percentages = [];
        var reporter = new ProgressReporter(ProgressAdapters.FromPercent(percentages.Add), clock);

        using (ProgressScope reading = reporter.BeginPhase(ProgressPhase.Reading, 0.85, 20, ProgressUnit.Parts))
        {
            for (int i = 0; i < 20; i++)
            {
                clock.Advance(s_interval);
                reading.Advance();
            }

            reading.Complete();
        }

        using (ProgressScope resolving = reporter.BeginPhase(ProgressPhase.Resolving, 0.15, null, ProgressUnit.Items))
        {
            for (int i = 0; i < 30; i++)
            {
                clock.Advance(s_interval);
                resolving.Advance();
            }

            resolving.Complete();
        }

        reporter.Complete();

        Assert.IsGreaterThan(5, percentages.Count);
        Assert.AreEqual(0.0, percentages[0]);
        Assert.AreEqual(100.0, percentages[^1]);
        for (int i = 1; i < percentages.Count; i++)
        {
            Assert.IsTrue(percentages[i] >= percentages[i - 1] && percentages[i] <= 100, $"percentage {i}");
        }
    }

    [TestMethod]
    public void WithReporter_AFailedOperation_NeverReachesOneHundred()
    {
        var clock = new TestClock();
        List<double> percentages = [];
        var reporter = new ProgressReporter(ProgressAdapters.FromPercent(percentages.Add), clock);

        Assert.Throws<InvalidOperationException>(() =>
        {
            using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Writing, 1, 100, ProgressUnit.Parts);
            for (int i = 0; i < 40; i++)
            {
                clock.Advance(s_interval);
                scope.Advance();
            }

            throw new InvalidOperationException("The operation failed.");
        });

        Assert.AreEqual(0.0, percentages[0]);
        Assert.IsTrue(percentages.All(static percent => percent < 100));
    }

    [TestMethod]
    public void WithReporter_ACallbackThatThrows_AbortsTheOperation()
    {
        var clock = new TestClock();
        var reporter = new ProgressReporter(ProgressAdapters.FromPercent(static percent =>
        {
            if (percent >= 50)
            {
                throw new OperationCanceledException("The user pressed cancel.");
            }
        }), clock);

        using ProgressScope scope = reporter.BeginPhase(ProgressPhase.Reading, 1, 10, ProgressUnit.Parts);

        Assert.Throws<OperationCanceledException>(() =>
        {
            for (int i = 0; i < 10; i++)
            {
                clock.Advance(s_interval);
                scope.Advance();
            }
        });
        Assert.IsLessThan(10, scope.Completed);
    }
}
