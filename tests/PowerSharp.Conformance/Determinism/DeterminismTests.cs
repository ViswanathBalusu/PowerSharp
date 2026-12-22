// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Determinism;

/// <summary>The entry of the child process of <see cref="DeterminismHarness"/>; without a job it does nothing.</summary>
[TestClass]
public sealed class DeterminismChildTests
{
    [TestMethod]
    public void Child_DoesTheJobItWasGiven()
    {
        if (Environment.GetEnvironmentVariable(DeterminismHarness.JobVariable) is { Length: > 0 } job)
        {
            DeterminismHarness.RunJob(job);
        }
    }
}

/// <summary>Every registered subject over a minimal deck and the team-authored decks of the corpus (FR-TST-280).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-TST-280")]
public sealed class DeterminismTests
{
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void RegisteredSubjects_GiveTheSameBytesInEveryRun()
    {
        (string, byte[])[] inputs =
        [
            ("minimal", MinimalPptx.Transitional()),
            .. CorpusApi.Query("format:pptx and not malformed and not hostile")
                .Where(static f => f.IsCached && f.Id.StartsWith("team-authored/", StringComparison.Ordinal))
                .Select(static f => (f.Id, f.ReadAllBytes())),
        ];

        foreach (DeterminismSubject subject in DeterminismSubjects.All)
        {
            Assert.IsNull(DeterminismHarness.Run(subject, inputs));
        }
    }
}
