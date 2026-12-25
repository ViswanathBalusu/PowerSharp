// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz target of the compound file reader (T06.13.04, TR-PKG-016): its seeds, the reading of every stream, the damage that a
/// hostile file does to the FAT, the directory and the sizes (written out at the byte offsets that [MS-CFB] fixes), and a short seeded
/// campaign with the CFB mutator. The expected entries and bytes are built by the independent <see cref="CfbBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PKG-016")]
public sealed class CfbTargetTests
{
    private const uint PlainToken = 0xE391C05F;

    // The layout of CfbSeeds.RegularStreamFile: header, FAT at sector 0, directory at sector 1, the stream in sectors 2 to 9.
    private const int FatOffset = 512;
    private const int StreamEntryOffset = 1024 + 128;

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("cfb", out IFuzzTarget? target), "The target 'cfb' is not registered.");
        return target;
    }

    private static FuzzExecution Run(ReadOnlySpan<byte> input)
    {
        return Engine.RunInput(Target(), input);
    }

    private static byte[] Built(Action<CfbEntrySpec> fill)
    {
        var builder = new CfbBuilder();
        fill(builder.Root);
        return builder.Build();
    }

    private static string DescribeViolation(FuzzExecution execution)
    {
        return execution.Verdict.Primary is { } violation ? $"{violation.Kind} {violation.Message}" : string.Empty;
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Target_IsRegisteredForCompoundFilesWithADeterminismCheck()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Cfb, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
    }

    [TestMethod]
    public void Seeds_FitTheEngineLimitAndPassTheOracle()
    {
        IReadOnlyList<ReadOnlyMemory<byte>> seeds = Target().Seeds;

        Assert.HasCount(5, seeds);
        foreach (ReadOnlyMemory<byte> seed in seeds)
        {
            Assert.IsLessThanOrEqualTo(FuzzCampaignOptions.DefaultMaxInputLength, seed.Length);
            CollectionAssert.AreEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }, seed[..8].ToArray());
            FuzzExecution execution = Run(seed.ToArray());
            Assert.IsNull(execution.Verdict.Primary, DescribeViolation(execution));
        }
    }

    [TestMethod]
    public void PresentationSeed_ReadsEveryStream_WhateverTheLayoutOfTheFile()
    {
        byte[] built = Built(root =>
        {
            root.AddStream("PowerPoint Document", CfbSeeds.Pattern(1000, 1));
            root.AddStream("Current User", CfbSeeds.CurrentUser(PlainToken));
            root.AddStream("\u0005SummaryInformation", CfbSeeds.Pattern(300, 2));
        });

        FuzzExecution seed = Run(Target().Seeds[0].ToArray());
        FuzzExecution reference = Run(built);

        // Three entries, three streams read. The digest does not depend on where the sectors are, so the two files agree.
        Assert.AreEqual(6, seed.Result.Elements);
        Assert.AreEqual("ok", seed.Result.Outcome);
        Assert.AreEqual(reference.Result.Digest, seed.Result.Digest);
        Assert.IsTrue(seed.Result.Digest!.StartsWith("v3:", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AChangedByteInAStream_ChangesTheDigest()
    {
        byte[] content = CfbSeeds.Pattern(300, 2);
        byte[] changed = (byte[])content.Clone();
        changed[299] ^= 0x01;

        string original = Run(Built(root => root.AddStream("Stream", content))).Result.Digest!;
        string other = Run(Built(root => root.AddStream("Stream", changed))).Result.Digest!;

        Assert.AreNotEqual(original, other);
    }

    [TestMethod]
    public void NestedSeed_CountsStoragesAndStreamsBelowTheRoot()
    {
        // ObjectPool and its child are storages, then three streams: 5 entries and 3 streams that were read.
        FuzzExecution seed = Run(Target().Seeds[1].ToArray());

        Assert.AreEqual(8, seed.Result.Elements);
        Assert.AreEqual("ok", seed.Result.Outcome);
    }

    [TestMethod]
    public void EmptyAndEncryptedPackageSeeds_AreReadWithoutEntriesAndWithTwoStreams()
    {
        Assert.AreEqual(4, Run(Target().Seeds[2].ToArray()).Result.Elements);
        FuzzExecution empty = Run(Target().Seeds[3].ToArray());
        Assert.AreEqual(0, empty.Result.Elements);
        Assert.AreEqual("ok", empty.Result.Outcome);
    }

    [TestMethod]
    public void RegularStream_IsReadThroughTheFatChain()
    {
        byte[] file = CfbSeeds.RegularStreamFile(4096);
        Assert.AreEqual(512 * 11, file.Length);

        FuzzExecution execution = Run(file);
        FuzzExecution reference = Run(Built(root => root.AddStream("Stream", CfbSeeds.Pattern(4096, 7))));

        Assert.IsNull(execution.Verdict.Primary, DescribeViolation(execution));
        Assert.AreEqual(2, execution.Result.Elements);
        Assert.AreEqual("ok", execution.Result.Outcome);
        Assert.AreEqual(reference.Result.Digest, execution.Result.Digest);
    }

    [TestMethod]
    public void RegularStreamSeed_CutOffInItsChain_IsAStreamErrorNotAFinding()
    {
        FuzzExecution execution = Run(Target().Seeds[4].ToArray());

        Assert.IsNull(execution.Verdict.Primary, DescribeViolation(execution));
        Assert.AreEqual("stream-error", execution.Result.Outcome);
        Assert.AreEqual(1, execution.Result.Elements);
    }

    [TestMethod]
    public void AFatCycleInAStream_IsAStreamError()
    {
        byte[] file = CfbSeeds.RegularStreamFile(4096);

        // Sector 5 in the middle of the chain points back to sector 3, so the chain 2, 3, 4, 5 never ends.
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(FatOffset + (4 * 5)), 3);
        FuzzExecution execution = Run(file);

        Assert.IsNull(execution.Verdict.Primary, DescribeViolation(execution));
        Assert.AreEqual("stream-error", execution.Result.Outcome);
    }

    [TestMethod]
    public void AStreamSizeBeyondItsChainAndBeyondTheFile_IsNeverAFinding()
    {
        foreach (uint size in new uint[] { 4097, 8192, 0x7FFFFFFF, 0xFFFFFFFF })
        {
            byte[] file = CfbSeeds.RegularStreamFile(4096);
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(StreamEntryOffset + 0x78), size);

            FuzzExecution execution = Run(file);

            // The reader may tolerate a size that its chain cannot hold (with a diagnostic), fail the stream, or reject the file; whatever it
            // does, a stream that reads must yield its declared length, which the target checks.
            Assert.IsNull(execution.Verdict.Primary, $"{size}: {DescribeViolation(execution)}");
        }
    }

    [TestMethod]
    public void ARootThatIsItsOwnChild_IsRejectedWithTheReadersException()
    {
        byte[] file = CfbSeeds.RegularStreamFile(4096);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(1024 + 0x4C), 0);

        FuzzExecution execution = Run(file);

        Assert.IsNull(execution.Verdict.Primary, DescribeViolation(execution));
        Assert.IsNotNull(execution.Verdict.AcceptedExceptionType);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    public void APresentationSeedCutAtEveryLength_IsNeverAFinding(int first)
    {
        // Eight tests side by side take every eighth length each, so that together they take every one.
        const int Parts = 8;
        byte[] seed = Target().Seeds[0].ToArray();

        for (int length = first; length < seed.Length; length += Parts)
        {
            FuzzExecution execution = Run(seed.AsSpan(0, length));

            Assert.IsNull(execution.Verdict.Primary, $"cut at {length}: {DescribeViolation(execution)}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ThreeThousandSeededMutations_FindNothingAndGrowTheCorpus()
    {
        IFuzzTarget target = Target();
        var stopwatch = Stopwatch.StartNew();

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261211, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(30) });

        stopwatch.Stop();
        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThanOrEqualTo(3_000L, result.Executions, $"The campaign stopped after {result.Executions} inputs ({result.StopReason}).");
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The campaign found no new behaviour.");
        Assert.IsLessThan(TimeSpan.FromSeconds(20), stopwatch.Elapsed);
    }
}
