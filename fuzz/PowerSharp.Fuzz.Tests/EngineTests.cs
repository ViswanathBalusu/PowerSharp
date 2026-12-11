// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the engine loop of T36.06.02 (FR-TST-210, FR-TST-211, spec 36 section 6.7).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EngineTests
{
    private static FuzzCampaignOptions Options(long seed, long inputs)
    {
        return new FuzzCampaignOptions { Seed = seed, MaxInputs = inputs, MaxDuration = Timeout.InfiniteTimeSpan };
    }

    // ------------------------------------------------------------------ determinism

    [TestMethod]
    [Requirement("FR-TST-210")]
    [TestCategory(TestCategories.Determinism)]
    public void Run_SameSeed_ProducesTheSameInputs()
    {
        var first = new RecordingTarget("recording", "abc", "(1)");
        var second = new RecordingTarget("recording", "abc", "(1)");

        FuzzCampaignResult firstResult = new Engine().Run(first, Options(42, 3_000));
        FuzzCampaignResult secondResult = new Engine().Run(second, Options(42, 3_000));

        Assert.HasCount(3_000, first.Inputs);
        Assert.HasCount(first.Inputs.Count, second.Inputs);
        for (int i = 0; i < first.Inputs.Count; i++)
        {
            CollectionAssert.AreEqual(first.Inputs[i], second.Inputs[i], $"Input {i} differs.");
        }

        Assert.AreEqual(firstResult.Behaviours, secondResult.Behaviours);
        Assert.HasCount(firstResult.Corpus.Count, secondResult.Corpus);
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void Run_OtherSeed_ProducesOtherInputs()
    {
        var first = new RecordingTarget("recording", "abc");
        var second = new RecordingTarget("recording", "abc");

        _ = new Engine().Run(first, Options(1, 200));
        _ = new Engine().Run(second, Options(2, 200));

        Assert.IsFalse(first.Inputs.Zip(second.Inputs).All(static pair => pair.First.AsSpan().SequenceEqual(pair.Second)), "Two seeds produced the same 200 inputs.");
    }

    [TestMethod]
    public void FuzzRandom_SameSeed_GivesTheSameSequenceWithinBounds()
    {
        var first = new FuzzRandom(0);
        var second = new FuzzRandom(0);
        HashSet<int> seen = [];

        for (int i = 0; i < 1_000; i++)
        {
            int value = first.Next(7);
            Assert.AreEqual(value, second.Next(7));
            Assert.IsTrue(value is >= 0 and < 7, $"{value} is out of range.");
            seen.Add(value);
        }

        Assert.HasCount(7, seen, "Seed 0 must still give every value.");
    }

    [TestMethod]
    public void FuzzRandom_KnownSeed_GivesAFixedSequence()
    {
        // The sequence is part of what a seed reproduces (SR-TST-006): changing the generator changes Engine.EngineVersion.
        var random = new FuzzRandom(1);

        ulong[] values = [random.NextUInt64(), random.NextUInt64(), random.NextUInt64()];
        var again = new FuzzRandom(1);

        CollectionAssert.AreEqual(values, new[] { again.NextUInt64(), again.NextUInt64(), again.NextUInt64() });
        Assert.AreEqual(3, values.Distinct().Count());
    }

    // ------------------------------------------------------------------ the loop

    [TestMethod]
    public void Run_Seeds_RunFirstInOrder()
    {
        var target = new RecordingTarget("recording", "first", "second", "third");

        _ = new Engine().Run(target, Options(5, 10));

        Assert.AreEqual("first", Encoding.UTF8.GetString(target.Inputs[0]));
        Assert.AreEqual("second", Encoding.UTF8.GetString(target.Inputs[1]));
        Assert.AreEqual("third", Encoding.UTF8.GetString(target.Inputs[2]));
    }

    [TestMethod]
    public void Run_NoSeeds_StartsFromTheEmptyInput()
    {
        var target = new RecordingTarget("recording");

        FuzzCampaignResult result = new Engine().Run(target, Options(5, 50));

        Assert.IsEmpty(target.Inputs[0]);
        Assert.AreEqual(50L, result.Executions);
    }

    [TestMethod]
    [Requirement("FR-TST-218")]
    public void Run_InputLimit_StopsTheCampaign()
    {
        var target = new RecordingTarget("recording", "abc");

        FuzzCampaignResult result = new Engine().Run(target, Options(9, 1_234));

        Assert.AreEqual(1_234L, result.Executions);
        Assert.HasCount(1_234, target.Inputs);
        Assert.AreEqual(CampaignStopReason.InputLimit, result.StopReason);
        Assert.AreEqual("recording", result.Target);
        Assert.AreEqual(9L, result.Seed);
    }

    [TestMethod]
    [Requirement("FR-TST-218")]
    public void Run_TimeLimit_StopsTheCampaign()
    {
        var target = new RecordingTarget("recording", "abc");
        var options = new FuzzCampaignOptions { Seed = 3, MaxInputs = long.MaxValue, MaxDuration = TimeSpan.FromMilliseconds(200) };

        FuzzCampaignResult result = new Engine().Run(target, options);

        Assert.AreEqual(CampaignStopReason.TimeLimit, result.StopReason);
        Assert.IsGreaterThan(0L, result.Executions);
    }

    [TestMethod]
    public void Run_Cancellation_StopsTheCampaign()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        FuzzCampaignResult result = new Engine().Run(new RecordingTarget("recording", "abc"), Options(3, 1_000), cancellation.Token);

        Assert.AreEqual(CampaignStopReason.Cancelled, result.StopReason);
        Assert.AreEqual(0L, result.Executions);
    }

    [TestMethod]
    public void Run_MaxInputLength_CutsEveryInput()
    {
        var target = new RecordingTarget("recording", "a much longer seed than the limit allows");
        var options = new FuzzCampaignOptions { Seed = 4, MaxInputs = 2_000, MaxDuration = Timeout.InfiniteTimeSpan, MaxInputLength = 8 };

        _ = new Engine().Run(target, options);

        Assert.IsTrue(target.Inputs.All(static input => input.Length <= 8), "An input is longer than MaxInputLength.");
    }

    [TestMethod]
    [Requirement("FR-TST-211")]
    public void Run_EveryInput_RunsInItsOwnUntrustedScope()
    {
        var target = new RecordingTarget("recording", "abc");

        _ = new Engine().Run(target, Options(6, 100));

        Assert.HasCount(100, target.Limits);
        Assert.IsTrue(target.Limits.All(static limits => ReferenceEquals(limits, ResourceLimits.Untrusted)), "A run did not use ResourceLimits.Untrusted.");
        Assert.AreEqual(0, target.ScopesClosedDuringRun);
    }

    [TestMethod]
    [Requirement("FR-TST-210")]
    public void Run_NewBehaviour_GrowsTheCorpus()
    {
        // The element count is the input length, so longer inputs reach new buckets and join the corpus.
        var target = new RecordingTarget("recording", "a");

        FuzzCampaignResult result = new Engine().Run(target, Options(11, 2_000));

        Assert.IsGreaterThan(1, result.Corpus.Count);
        Assert.IsGreaterThanOrEqualTo(result.Corpus.Count - 1, result.Behaviours);
        Assert.AreEqual("a", Encoding.UTF8.GetString(result.Corpus[0].Span));
    }

    [TestMethod]
    public void Run_CorpusLimit_KeepsAtMostThatManyInputs()
    {
        var target = new RecordingTarget("recording", "a");
        var options = new FuzzCampaignOptions { Seed = 11, MaxInputs = 2_000, MaxDuration = Timeout.InfiniteTimeSpan, MaxCorpusSize = 3 };

        FuzzCampaignResult result = new Engine().Run(target, options);

        Assert.HasCount(3, result.Corpus);
    }

    // ------------------------------------------------------------------ the oracle

    [TestMethod]
    [Requirement("FR-TST-213")]
    public void Run_PlantedBug_IsFoundOncePerSignature()
    {
        FuzzCampaignResult result = new Engine().Run(new PlantedBugTarget(), Options(1, 2_000));

        Assert.HasCount(1, result.Findings);
        Finding finding = result.Findings[0];
        Assert.AreEqual(FindingKind.UnexpectedException, finding.Kind);
        Assert.AreEqual("planted-bug", finding.Target);
        Assert.AreEqual(Engine.EngineName, finding.EngineName);
        Assert.AreEqual(Engine.EngineVersion, finding.EngineVersion);
        Assert.AreEqual(1L, finding.Seed);
        Assert.IsGreaterThanOrEqualTo(0, finding.Input.Span.IndexOf("BUG"u8));
        Assert.IsTrue(result.Corpus.All(static input => input.Span.IndexOf("BUG"u8) < 0), "A failing input joined the corpus.");
    }

    [TestMethod]
    public void Run_FindingLimit_StopsTheCampaign()
    {
        var options = new FuzzCampaignOptions { Seed = 1, MaxInputs = 100_000, MaxDuration = Timeout.InfiniteTimeSpan, MaxFindings = 1 };

        FuzzCampaignResult result = new Engine().Run(new PlantedBugTarget(), options);

        Assert.AreEqual(CampaignStopReason.FindingLimit, result.StopReason);
        Assert.IsLessThan(100_000L, result.Executions);
    }

    [TestMethod]
    [Requirement("FR-TST-213")]
    public void Run_AcceptedException_IsNoFinding()
    {
        FuzzCampaignResult result = new Engine().Run(new RejectingTarget(), Options(2, 300));

        Assert.IsEmpty(result.Findings);
        Assert.AreEqual(1, result.Behaviours);
    }

    [TestMethod]
    [Requirement("FR-TST-213")]
    public void Run_DifferentResultOnARepeatedRun_IsADeterminismFinding()
    {
        FuzzCampaignResult result = new Engine().Run(new NondeterministicTarget(), Options(2, 10));

        Assert.HasCount(1, result.Findings);
        Assert.AreEqual(FindingKind.DeterminismDifference, result.Findings[0].Kind);
    }

    [TestMethod]
    [Requirement("FR-TST-213")]
    public void RunInput_FailedDebugAssertion_IsAFindingEvenWhenSwallowed()
    {
#if DEBUG
        FuzzExecution execution = Engine.RunInput(new AssertingTarget(), [1]);

        Assert.AreEqual(FindingKind.DebugAssertion, execution.Verdict.Primary?.Kind);
        Assert.Contains("planted assertion", execution.Observation.AssertionMessage ?? string.Empty);
        Assert.IsNull(execution.Observation.Exception);
#else
        Assert.Inconclusive("Debug.Assert is compiled out of a Release build.");
#endif
    }

    [TestMethod]
    public void RunInput_PassingAssertion_IsClean()
    {
        FuzzExecution execution = Engine.RunInput(new AssertingTarget(), []);

        Assert.AreEqual(RunOutcome.Clean, execution.Verdict.Outcome);
    }

    [TestMethod]
    public void RunInput_Behaviour_HasTheOutcomeTheBucketAndTheLimit()
    {
        FuzzExecution clean = Engine.RunInput(new RecordingTarget("recording"), "12345"u8);
        FuzzExecution rejected = Engine.RunInput(new RejectingTarget(), [1]);

        Assert.AreEqual("r:digit|e3|d", clean.Behaviour);
        Assert.StartsWith("x:PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException:PS0511:", rejected.Behaviour);
        Assert.Contains(":MaxSlides|e0|d", rejected.Behaviour);
        Assert.AreEqual(RunOutcome.AcceptedFailure, rejected.Verdict.Outcome);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(-3, 0)]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 2)]
    [DataRow(4, 3)]
    [DataRow(1_000, 10)]
    public void Bucket_Counts_AreGroupedByPowersOfTwo(int count, int bucket)
    {
        Assert.AreEqual(bucket, Engine.Bucket(count));
    }

    [TestMethod]
    public void Run_NoApplicableMutator_Throws()
    {
        var options = new FuzzCampaignOptions { Mutators = [.. BaselineMutators.All.Where(static mutator => mutator.Kind == MutatorKind.Structure)] };

        Assert.ThrowsExactly<ArgumentException>(() => new Engine().Run(new RejectingTarget(), options));
    }

    // ------------------------------------------------------------------ mutators

    [TestMethod]
    public void BaselineMutators_RespectTheLengthLimitAndKeepTheInput()
    {
        byte[] input = Encoding.UTF8.GetBytes("(abc 123)");
        byte[] copy = [.. input];
        var context = new MutationContext(new FuzzRandom(8), 12, [Encoding.UTF8.GetBytes("token")]);

        foreach (IMutator mutator in BaselineMutators.All)
        {
            for (int i = 0; i < 200; i++)
            {
                byte[] output = mutator.Mutate(input, context);
                Assert.IsLessThanOrEqualTo(12, output.Length, $"{mutator.Name} made an input of {output.Length} bytes.");
                _ = mutator.Mutate([], context);
            }

            CollectionAssert.AreEqual(copy, input, $"{mutator.Name} changed its input.");
        }
    }

    [TestMethod]
    public void BaselineMutators_NamesAreUniqueAndKindsMatchTheFormats()
    {
        Assert.AreEqual(BaselineMutators.All.Count, BaselineMutators.All.Select(static mutator => mutator.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.IsTrue(BaselineMutators.All.Where(static mutator => mutator.Kind == MutatorKind.Byte).All(static mutator => mutator.AppliesTo(FuzzInputFormat.Zip)));
        Assert.IsFalse(BaselineMutators.All.Where(static mutator => mutator.Kind == MutatorKind.Structure).Any(static mutator => mutator.AppliesTo(FuzzInputFormat.Zip)));
    }

    [TestMethod]
    public void DefaultMutators_StartWithTheBaselineAndIncludeEveryMutatorSetOnce()
    {
        IReadOnlyList<IMutator> all = DefaultMutators.All;
        Assert.AreEqual(all.Count, all.Select(static mutator => mutator.Name).Distinct(StringComparer.Ordinal).Count());
        CollectionAssert.AreEqual(BaselineMutators.All.ToArray(), all.Take(BaselineMutators.All.Count).ToArray());
        foreach (IMutator mutator in ByteMutators.All.Concat(StructureMutators.All))
        {
            Assert.IsTrue(all.Contains(mutator), $"{mutator.Name} is missing from the default mutators.");
        }

        Assert.IsTrue(all.Any(static mutator => mutator is ZipMutator && mutator.AppliesTo(FuzzInputFormat.Zip)));
        Assert.IsTrue(all.Any(static mutator => mutator is XmlMutator));
    }

    [TestMethod]
    public void Options_InvalidValues_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FuzzCampaignOptions { MaxInputs = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FuzzCampaignOptions { MaxDuration = TimeSpan.Zero });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FuzzCampaignOptions { MaxInputLength = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FuzzCampaignOptions { MaxCorpusSize = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FuzzCampaignOptions { MaxFindings = 0 });
        Assert.AreEqual(Timeout.InfiniteTimeSpan, new FuzzCampaignOptions { MaxDuration = Timeout.InfiniteTimeSpan }.MaxDuration);
    }
}
