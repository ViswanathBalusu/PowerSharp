// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing.Limits;

namespace PowerSharp.Testing.Tests;

/// <summary>
/// Tests of <see cref="LimitAssertions"/> and <see cref="LimitCoverageReport"/> (T05.13.03, TR-DIA-005, FR-DIA-138) with synthetic
/// operations whose need is known by construction: the kit must find the need, exceed the limit by one unit, check the action, the
/// code and the properties, and name each kind of deliberate defect.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DIA-005")]
public sealed class LimitAssertionsTests
{
    /// <summary>An operation that looks at <paramref name="items"/> items against a per-item limit, as a parser does for a count.</summary>
    private static Action<LimitRun> CheckItems(LimitId limit, long items)
    {
        return run => run.Budget.Check(limit, items);
    }

    private static AssertFailedException Fails(LimitId limit, Action<LimitRun> operation, LimitAssertionOptions? options = null)
    {
        return Assert.ThrowsExactly<AssertFailedException>(() => LimitAssertions.ExceedsBy(limit, operation, options));
    }

    [TestMethod]
    [DataRow(2L)]
    [DataRow(3L)]
    [DataRow(17L)]
    [DataRow(255L)]
    [DataRow(1000L)]
    [DataRow(65_537L)]
    public void ExceedsBy_PerItemCheck_FindsTheNeedAndAssertsTheException(long items)
    {
        LimitExceedance result = LimitAssertions.ExceedsBy(LimitIds.MaxShapesPerSlide, CheckItems(LimitIds.MaxShapesPerSlide, items));

        Assert.AreEqual(items, result.Need);
        Assert.AreEqual(items - 1, result.ConfiguredValue);
        Assert.AreEqual(items, result.ObservedValue);
        Assert.AreEqual(LimitAction.Fail, result.Action);
        Assert.IsNotNull(result.Exception);
        Assert.AreEqual(LimitIds.MaxShapesPerSlide, result.Exception.LimitId);
        Assert.AreEqual("PS0511", result.Exception.Code.Value);
        Assert.AreEqual(1, result.Diagnostics.Count);
        Assert.AreEqual("PS0511", result.Diagnostics[0].Code.Value);
        Assert.IsLessThanOrEqualTo((int)Math.Ceiling(Math.Log2(ResourceLimits.Server.MaxShapesPerSlide)) + 4, result.Runs, "The search must halve the range.");
    }

    [TestMethod]
    public void ExceedsBy_KnownNeed_RunsTheOperationTwiceOnly()
    {
        LimitExceedance result = LimitAssertions.ExceedsBy(
            LimitIds.MaxShapesPerSlide,
            CheckItems(LimitIds.MaxShapesPerSlide, 4096),
            new LimitAssertionOptions { KnownNeed = 4096 });

        Assert.AreEqual(2, result.Runs);
        Assert.AreEqual(4095L, result.ConfiguredValue);
    }

    [TestMethod]
    public void ExceedsBy_KnownNeedThatIsTooHigh_FailsBecauseTheOperationExceedsNothingBelowIt()
    {
        AssertFailedException failure = Fails(
            LimitIds.MaxShapesPerSlide,
            CheckItems(LimitIds.MaxShapesPerSlide, 10),
            new LimitAssertionOptions { KnownNeed = 12 });

        StringAssert.Contains(failure.Message, "expected ResourceLimitExceededException but the operation completed");
    }

    [TestMethod]
    public void ExceedsBy_CumulativeCharge_ReportsTheTotalThatDidNotFit()
    {
        LimitExceedance result = LimitAssertions.ExceedsBy(
            LimitIds.MaxPackageEntries,
            run =>
            {
                run.Budget.Charge(LimitIds.MaxPackageEntries, 30);
                run.Budget.Charge(LimitIds.MaxPackageEntries, 12);
                run.Budget.Charge(LimitIds.MaxPackageEntries, 8);
            });

        Assert.AreEqual(50L, result.Need);
        Assert.AreEqual(49L, result.Exception!.ConfiguredValue);
        Assert.AreEqual(50L, result.Exception.ObservedValue);
    }

    [TestMethod]
    public void ExceedsBy_NestingDepth_UsesTheIntegerLimit()
    {
        LimitExceedance result = LimitAssertions.ExceedsBy(
            LimitIds.MaxXmlDepth,
            run =>
            {
                var scopes = new Stack<IDisposable>();
                try
                {
                    for (int i = 0; i < 9; i++)
                    {
                        scopes.Push(run.Budget.EnterDepth(LimitIds.MaxXmlDepth));
                    }
                }
                finally
                {
                    while (scopes.Count > 0)
                    {
                        scopes.Pop().Dispose();
                    }
                }
            });

        Assert.AreEqual(9L, result.Need);
        Assert.AreEqual(8L, result.Exception!.ConfiguredValue);
        Assert.AreEqual(9L, result.Exception.ObservedValue);
    }

    [TestMethod]
    public void ExceedsBy_Ratio_SetsTheDoubleLimit()
    {
        LimitExceedance result = LimitAssertions.ExceedsBy(
            LimitIds.MaxCompressionRatio,
            run =>
            {
                Assert.AreEqual((double)run.Value, run.Limits.MaxCompressionRatio);
                run.Budget.Check(LimitIds.MaxCompressionRatio, 120);
            });

        Assert.AreEqual(120L, result.Need);
    }

    [TestMethod]
    public void ExceedsBy_TimeLimit_UsesTheClockAndExpectsPs0512()
    {
        LimitExceedance result = LimitAssertions.ExceedsBy(
            LimitIds.MaxDuration,
            run =>
            {
                Assert.AreEqual(TimeSpan.FromMilliseconds(run.Value), run.Limits.MaxDuration);
                CancellationCheckpoint checkpoint = run.Scope.CreateCheckpoint(1);
                run.Clock.Advance(TimeSpan.FromMilliseconds(750));
                checkpoint.Tick();
            });

        Assert.AreEqual(751L, result.Need);
        Assert.AreEqual(750L, result.ConfiguredValue);
        Assert.AreEqual("PS0512", result.Exception!.Code.Value);
        Assert.AreEqual("PS0512", result.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void ExceedsBy_ClampIsTheDefaultActionOfMaxImagePixels_AssertsPs0510AndNoException()
    {
        LimitExceedance result = LimitAssertions.ExceedsBy(
            LimitIds.MaxImagePixels,
            run =>
            {
                LimitDecision decision = run.Budget.Check(LimitIds.MaxImagePixels, 4_000_000);
                Assert.AreEqual(run.Value < 4_000_000 ? LimitDecision.Clamp : LimitDecision.WithinLimit, decision);
            });

        Assert.AreEqual(LimitAction.Clamp, result.Action);
        Assert.AreEqual(4_000_000L, result.Need);
        Assert.AreEqual(3_999_999L, result.ConfiguredValue);
        Assert.AreEqual(4_000_000L, result.ObservedValue);
        Assert.IsNull(result.Exception);
        Assert.AreEqual("PS0510", result.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void ExceedsBy_FailRequestedForALimitThatDefaultsToClamp_AssertsPs0511()
    {
        LimitExceedance result = LimitAssertions.ExceedsBy(
            LimitIds.MaxImagePixels,
            CheckItems(LimitIds.MaxImagePixels, 500),
            new LimitAssertionOptions { Action = LimitAction.Fail });

        Assert.AreEqual(LimitAction.Fail, result.Action);
        Assert.AreEqual("PS0511", result.Exception!.Code.Value);
    }

    [TestMethod]
    public void ExceedsBy_ClampRequestedForALimitThatOnlyFails_NamesTheLimit()
    {
        AssertFailedException failure = Fails(
            LimitIds.MaxXmlDepth,
            CheckItems(LimitIds.MaxXmlDepth, 5),
            new LimitAssertionOptions { Action = LimitAction.Clamp });

        StringAssert.Contains(failure.Message, "Clamp cannot be tested for MaxXmlDepth");
    }

    [TestMethod]
    public void ExceedsBy_ExpectedObservedValueAndLocation_AreChecked()
    {
        var location = new DiagnosticLocation(PartName: "/ppt/slides/slide1.xml", Line: 3);
        Action<LimitRun> operation = run => run.Budget.Check(LimitIds.MaxTextLength, 90, location);

        LimitExceedance result = LimitAssertions.ExceedsBy(
            LimitIds.MaxTextLength,
            operation,
            new LimitAssertionOptions { ExpectedObservedValue = 90, ExpectedLocation = location });
        Assert.AreEqual(location, result.Exception!.Location);

        AssertFailedException wrongObserved = Fails(LimitIds.MaxTextLength, operation, new LimitAssertionOptions { ExpectedObservedValue = 91 });
        StringAssert.Contains(wrongObserved.Message, "observed value 90 but 91 was expected");
        AssertFailedException wrongLocation = Fails(
            LimitIds.MaxTextLength,
            operation,
            new LimitAssertionOptions { ExpectedLocation = new DiagnosticLocation(PartName: "/other.xml") });
        StringAssert.Contains(wrongLocation.Message, "is located at /ppt/slides/slide1.xml:3");
    }

    [TestMethod]
    public void ExceedsBy_OperationThatIgnoresTheLimit_FailsAtTheSmallestValue()
    {
        AssertFailedException failure = Fails(LimitIds.MaxShapesPerSlide, _ => { });

        StringAssert.Contains(failure.Message, "completes with MaxShapesPerSlide set to 1");
    }

    [TestMethod]
    public void ExceedsBy_OperationThatThrowsSomethingElse_NamesTheException()
    {
        AssertFailedException failure = Fails(LimitIds.MaxShapesPerSlide, _ => throw new InvalidOperationException("boom"));

        StringAssert.Contains(failure.Message, "InvalidOperationException (boom)");
    }

    [TestMethod]
    public void ExceedsBy_OperationThatExceedsAnotherLimit_SaysWhichOne()
    {
        AssertFailedException failure = Fails(LimitIds.MaxShapesPerSlide, run => run.Budget.Check(LimitIds.MaxSlides, long.MaxValue));

        StringAssert.Contains(failure.Message, "exceeded the limit MaxSlides");
        StringAssert.Contains(failure.Message, "Baseline");
    }

    [TestMethod]
    public void ExceedsBy_OperationThatFailsWithoutReportingTheDiagnostic_IsDetected()
    {
        Action<LimitRun> operation = run =>
        {
            if (run.Value < 10)
            {
                throw new ResourceLimitExceededException(LimitIds.MaxShapesPerSlide, run.Value, 10);
            }
        };

        AssertFailedException failure = Fails(LimitIds.MaxShapesPerSlide, operation);
        StringAssert.Contains(failure.Message, "expected exactly one PS0511 diagnostic for MaxShapesPerSlide before the exception, but 0 were delivered");

        LimitExceedance accepted = LimitAssertions.ExceedsBy(LimitIds.MaxShapesPerSlide, operation, new LimitAssertionOptions { RequireDiagnostic = false });
        Assert.AreEqual(10L, accepted.Need);
    }

    [TestMethod]
    public void ExceedsBy_ExceptionWithTheWrongObservedValue_IsDetected()
    {
        AssertFailedException failure = Fails(
            LimitIds.MaxShapesPerSlide,
            run =>
            {
                if (run.Value < 10)
                {
                    run.Diagnostics.ThrowLimitExceeded(LimitIds.MaxShapesPerSlide, run.Value, run.Value - 3);
                }
            });

        StringAssert.Contains(failure.Message, "does not exceed the configured value 9");
    }

    [TestMethod]
    public void ExceedsBy_ClampThatThrows_IsDetected()
    {
        AssertFailedException failure = Fails(
            LimitIds.MaxImagePixels,
            run =>
            {
                if (run.Value < 10)
                {
                    run.Diagnostics.ThrowLimitExceeded(LimitIds.MaxImagePixels, run.Value, 10);
                }
            });

        StringAssert.Contains(failure.Message, "must complete when the action of MaxImagePixels is Clamp");
    }

    [TestMethod]
    public void ExceedsBy_LeakedPooledBuffer_IsDetectedUnlessAllowed()
    {
        Action<LimitRun> operation = run =>
        {
            _ = run.Scope.Buffers.Rent<byte>(16);
            run.Budget.Check(LimitIds.MaxShapesPerSlide, 6);
        };

        AssertFailedException failure = Fails(LimitIds.MaxShapesPerSlide, operation);
        StringAssert.Contains(failure.Message, "pooled buffers were still rented");

        LimitExceedance accepted = LimitAssertions.ExceedsBy(LimitIds.MaxShapesPerSlide, operation, new LimitAssertionOptions { RequireCleanScope = false });
        Assert.AreEqual(6L, accepted.Need);
    }

    [TestMethod]
    public void ExceedsBy_OtherLimitsKeepTheBaseline()
    {
        ResourceLimits baseline = ResourceLimits.Untrusted;
        var seen = new List<long>();

        LimitAssertions.ExceedsBy(
            LimitIds.MaxShapesPerSlide,
            run =>
            {
                seen.Add(run.Limits.MaxSlides);
                seen.Add(run.Limits.MaxXmlDepth);
                run.Budget.Check(LimitIds.MaxShapesPerSlide, 7);
            },
            new LimitAssertionOptions { Baseline = baseline });

        Assert.IsTrue(seen.Where((_, index) => index % 2 == 0).All(value => value == 2000));
        Assert.IsTrue(seen.Where((_, index) => index % 2 == 1).All(value => value == 128));
    }

    [TestMethod]
    public void ExceedsBy_DependentLimits_AreLoweredOnlyOnRequest()
    {
        static void Operation(LimitRun run)
        {
            run.Limits.Validate();
            run.Budget.Charge(LimitIds.MaxTotalUncompressedBytes, 5_000);
        }

        AssertFailedException failure = Fails(LimitIds.MaxTotalUncompressedBytes, Operation);
        StringAssert.Contains(failure.Message, "MaxEntryUncompressedBytes");

        LimitExceedance result = LimitAssertions.ExceedsBy(
            LimitIds.MaxTotalUncompressedBytes,
            Operation,
            new LimitAssertionOptions { AdjustDependentLimits = true });
        Assert.AreEqual(5_000L, result.Need);
    }

    [TestMethod]
    public async Task ExceedsByAsync_AsynchronousOperation_Works()
    {
        LimitExceedance result = await LimitAssertions.ExceedsByAsync(
            LimitIds.MaxSlides,
            async run =>
            {
                await Task.Yield();
                run.Budget.Check(LimitIds.MaxSlides, 33);
            });

        Assert.AreEqual(33L, result.Need);
    }

    [TestMethod]
    public void ExceedsBy_AssertionFailureInsideTheOperation_IsNotReportedAsAnotherException()
    {
        AssertFailedException failure = Fails(LimitIds.MaxSlides, _ => Assert.Fail("inner assertion"));

        StringAssert.Contains(failure.Message, "inner assertion");
    }

    [TestMethod]
    public void ExceedsBy_SuccessfulCall_RecordsTheLimitAsExercised()
    {
        LimitAssertions.ExceedsBy(LimitIds.MaxTagsPerOwner, CheckItems(LimitIds.MaxTagsPerOwner, 5));

        CollectionAssert.Contains(LimitAssertions.Exercised.ToList(), LimitIds.MaxTagsPerOwner);
    }

    [TestMethod]
    public void ExceedsBy_NullArguments_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => LimitAssertions.ExceedsBy(LimitIds.MaxSlides, null!));
        Assert.ThrowsExactly<ArgumentException>(() => LimitAssertions.ExceedsBy(new LimitId("NoSuchLimit"), _ => { }));
    }

    [TestMethod]
    public void Report_CreateFromACoveredSubset_ListsTheRestInCatalogOrder()
    {
        var report = LimitCoverageReport.Create([LimitIds.MaxSlides, LimitIds.MaxXmlDepth, new LimitId("Unknown")]);

        Assert.AreEqual(LimitIds.All.Count, report.Total);
        Assert.AreEqual(2, report.Covered.Count);
        Assert.AreEqual(LimitIds.All.Count - 2, report.Uncovered.Count);
        CollectionAssert.AreEqual(
            LimitIds.All.Where(id => id != LimitIds.MaxSlides && id != LimitIds.MaxXmlDepth).ToList(),
            report.Uncovered.ToList());
        string text = report.ToString();
        StringAssert.StartsWith(text, (LimitIds.All.Count - 2) + " of " + LimitIds.All.Count + " limits of spec 05 section 8.1 have no test that references them:");
        StringAssert.Contains(text, "\n  MaxInputBytes");
        Assert.IsFalse(text.Contains("MaxXmlDepth", StringComparison.Ordinal));
        Assert.ThrowsExactly<AssertFailedException>(report.AssertAllCovered);
    }

    [TestMethod]
    public void Report_AllCovered_SaysSoAndPasses()
    {
        var report = LimitCoverageReport.Create(LimitIds.All);

        Assert.AreEqual(0, report.Uncovered.Count);
        Assert.AreEqual("Every one of the " + LimitIds.All.Count + " limits of spec 05 section 8.1 is referenced by a test.", report.ToString());
        report.AssertAllCovered();
    }

    [TestMethod]
    public void Report_FromSources_FindsReferencesAndSkipsBuildOutput()
    {
        using var temp = new TestTempDirectory();
        temp.WriteAllText("a/Alpha.cs", "var x = LimitIds.MaxXmlDepth; var y = LimitIds . MaxSlides; var z = LimitIds.All; ");
        temp.WriteAllText("b/Beta.cs", "string n = nameof(ResourceLimits.MaxImagePixels); string m = nameof(PowerSharp.Primitives.Limits.ResourceLimits.MaxTextLength);");
        temp.WriteAllText("b/obj/Generated.cs", "var g = LimitIds.MaxCustomColors;");
        temp.WriteAllText("b/bin/Other.cs", "var g = LimitIds.MaxSections;");
        temp.WriteAllText("b/Notes.txt", "LimitIds.MaxMasters");
        temp.WriteAllText("b/Comment.cs", "// the string \"MaxMasters\" is not a reference");

        var report = LimitCoverageReport.FromSources([temp.Path], includeExercised: false);

        CollectionAssert.AreEqual(
            LimitIds.All.Where(id => id.Name is "MaxXmlDepth" or "MaxSlides" or "MaxImagePixels" or "MaxTextLength").ToList(),
            report.Covered.ToList());
        Assert.AreEqual("a/Alpha.cs", report.GetEvidence(LimitIds.MaxXmlDepth));
        Assert.AreEqual("b/Beta.cs", report.GetEvidence(LimitIds.MaxTextLength));
        Assert.IsNull(report.GetEvidence(LimitIds.MaxCustomColors));
        Assert.IsNull(report.GetEvidence(LimitIds.MaxSections));
        Assert.IsNull(report.GetEvidence(LimitIds.MaxMasters));
    }

    [TestMethod]
    public void Report_FromSources_CountsLimitsExercisedInThisProcess()
    {
        using var temp = new TestTempDirectory();
        LimitAssertions.ExceedsBy(LimitIds.MaxCustomXmlParts, CheckItems(LimitIds.MaxCustomXmlParts, 3));

        var report = LimitCoverageReport.FromSources([temp.Path]);
        var without = LimitCoverageReport.FromSources([temp.Path], includeExercised: false);

        Assert.AreEqual("ExceedsBy", report.GetEvidence(LimitIds.MaxCustomXmlParts));
        Assert.IsNull(without.GetEvidence(LimitIds.MaxCustomXmlParts));
        Assert.AreEqual(LimitIds.All.Count, without.Uncovered.Count);
    }

    [TestMethod]
    public void Report_FromSources_MissingDirectoryIsRejected()
    {
        using var temp = new TestTempDirectory();

        Assert.ThrowsExactly<DirectoryNotFoundException>(() => LimitCoverageReport.FromSources([temp.GetPath("missing")]));
        Assert.ThrowsExactly<ArgumentNullException>(() => LimitCoverageReport.FromSources(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => LimitCoverageReport.Create(null!));
    }

    [TestMethod]
    public void Report_FromRepositoryTests_ScansThisTestTree()
    {
        var report = LimitCoverageReport.FromRepositoryTests(includeExercised: false);

        Assert.IsNotNull(report.GetEvidence(LimitIds.MaxXmlDepth), "Tests of other epics reference MaxXmlDepth.");
        Assert.AreEqual(LimitIds.All.Count, report.Covered.Count + report.Uncovered.Count);
    }
}
