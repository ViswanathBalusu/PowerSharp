// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Conformance.Agent;
using PowerSharp.Conformance.Svg;
using PowerSharp.Conformance.Xps;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Determinism;

/// <summary>The entry of the child process of <see cref="DeterminismHarness"/>; without a job it does nothing.</summary>
[TestClass]
public sealed class DeterminismChildTests
{
    [TestMethod]
    [Timeout(600_000)] // the harness waits as long for its child
    public void Child_DoesTheJobItWasGiven()
    {
        if (Environment.GetEnvironmentVariable(DeterminismHarness.JobVariable) is { Length: > 0 } job)
        {
            DeterminismHarness.RunJob(job);
        }
    }
}

/// <summary>
/// The hashes of the outputs for the comparison across RIDs (T36.16.03): when <c>POWERSHARP_DETERMINISM_HASHES</c> names a file, every
/// registered subject, and those of <see cref="Pptx.VerbatimAndDeterminismTests"/>, <see cref="ApplyDeterminismTests"/> and the XPS, SVG and EMF exports, runs once over the inputs and its lines go to the file (<c>tools/determinism/CompareHashes.cs</c>); otherwise nothing runs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-TST-280")]
public sealed class DeterminismHashTests
{
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)] // as the other suites over the whole corpus
    public void Hashes_OfTheOutputs_AreWrittenWhenAsked()
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_DETERMINISM_HASHES") is not { Length: > 0 } file)
        {
            return;
        }

        List<string> lines = [];
        foreach (DeterminismSubject subject in (DeterminismSubject[])[.. DeterminismSubjects.All, .. Pptx.VerbatimAndDeterminismTests.Subjects, ApplyDeterminismTests.Subject, .. XpsDeterminismTests.Subjects, .. SvgDeterminismTests.Subjects])
        {
            foreach ((string name, byte[] data) in DeterminismTests.Inputs())
            {
                lines.Add(subject.Name + "\t" + name + "\t" + Convert.ToHexString(SHA256.HashData(subject.Produce(data))));
            }
        }

        File.WriteAllLines(file, lines);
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
        (string, byte[])[] inputs = Inputs();
        foreach (DeterminismSubject subject in DeterminismSubjects.All)
        {
            Assert.IsNull(DeterminismHarness.Run(subject, inputs));
        }
    }

    internal static (string, byte[])[] Inputs()
    {
        return
        [
            ("minimal", MinimalPptx.Transitional()),
            .. CorpusApi.Query("format:pptx and not malformed and not hostile")
                .Where(static f => f.IsCached && f.Id.StartsWith("team-authored/", StringComparison.Ordinal))
                .Select(static f => (f.Id, f.ReadAllBytes())),
        ];
    }
}
