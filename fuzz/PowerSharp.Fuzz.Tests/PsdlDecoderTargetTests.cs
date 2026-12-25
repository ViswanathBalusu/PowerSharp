// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz target of the binary display list decoder (T03.10.06, TR-DLS-004, FR-DLS-083): its seeds are the golden files of
/// <c>tests/fixtures/psdl</c>, a rejected file is an outcome and not a finding, and a campaign of 10,000 seeded mutations ends within 30 seconds
/// with no other exception type escaping the decoder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DLS-004")]
[Requirement("FR-DLS-083")]
public sealed class PsdlDecoderTargetTests
{
    private const string TargetName = "psdl";

    // A golden file of 568 bytes, small enough to cut at every byte offset.
    private const string SmallGolden = "fill-star-evenodd";

    private static string GoldenFolder
    {
        get
        {
            for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                string candidate = Path.Combine(directory.FullName, "tests", "fixtures", "psdl");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new DirectoryNotFoundException("tests/fixtures/psdl was not found above " + AppContext.BaseDirectory);
        }
    }

    private static string[] GoldenFiles => [.. Directory.GetFiles(GoldenFolder, "*.psdl").Order(StringComparer.Ordinal)];

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(TargetName, out IFuzzTarget? target), "The target 'psdl' is not registered.");
        return target;
    }

    private static FuzzExecution Run(byte[] input)
    {
        return Engine.RunInput(Target(), input);
    }

    // ------------------------------------------------------------------ registration and seeds

    [TestMethod]
    public void Target_IsRegisteredAsBytesWithADeterminismCheck()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Bytes, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
    }

    [TestMethod]
    public void Seeds_AreTheGoldenFilesInNameOrderThenAnEmptyList()
    {
        string[] files = GoldenFiles;
        IReadOnlyList<ReadOnlyMemory<byte>> seeds = Target().Seeds;

        Assert.IsGreaterThanOrEqualTo(60, files.Length);
        Assert.HasCount(files.Length + 1, seeds);
        for (int i = 0; i < files.Length; i++)
        {
            CollectionAssert.AreEqual(File.ReadAllBytes(files[i]), seeds[i].ToArray(), Path.GetFileName(files[i]));
        }

        // The last seed is a file of the encoder with no command at all, and the decoder accepts it.
        FuzzExecution empty = Run(seeds[^1].ToArray());
        Assert.AreEqual("ok", empty.Result.Outcome);
        Assert.AreEqual(0, empty.Result.Elements);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void EveryGoldenFile_IsDecodedWithItsGlyphRunsAndPassesTheOracle()
    {
        foreach (string file in GoldenFiles)
        {
            FuzzExecution execution = Run(File.ReadAllBytes(file));

            Assert.IsNull(execution.Verdict.Primary, $"{Path.GetFileName(file)}: {execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
            Assert.AreEqual("ok", execution.Result.Outcome, Path.GetFileName(file));
            Assert.IsGreaterThan(0, execution.Result.Elements, Path.GetFileName(file));
            Assert.IsNotNull(execution.Result.Digest, Path.GetFileName(file));
        }
    }

    // ------------------------------------------------------------------ rejection is an outcome

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void AGoldenFileCutAtEveryOffset_IsRejectedWithoutAFinding()
    {
        byte[] golden = File.ReadAllBytes(Path.Combine(GoldenFolder, SmallGolden + ".psdl"));
        Assert.IsLessThan(1024, golden.Length);

        for (int length = 0; length < golden.Length; length++)
        {
            FuzzExecution execution = Run(golden[..length]);

            Assert.IsNull(execution.Verdict.Primary, $"cut at {length}: {execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
            StringAssert.StartsWith(execution.Result.Outcome, "malformed@", $"cut at {length}");
        }
    }

    [TestMethod]
    public void AnotherMajorVersion_IsAnUnsupportedVersionOutcome()
    {
        byte[] golden = File.ReadAllBytes(Path.Combine(GoldenFolder, SmallGolden + ".psdl"));
        BinaryPrimitives.WriteUInt16LittleEndian(golden.AsSpan(4), 2);

        FuzzExecution execution = Run(golden);

        Assert.IsNull(execution.Verdict.Primary);
        StringAssert.StartsWith(execution.Result.Outcome, "unsupported-version@");
    }

    [TestMethod]
    public void ABadMagic_IsAMalformedOutcomeAtTheStartOfTheFile()
    {
        byte[] golden = File.ReadAllBytes(Path.Combine(GoldenFolder, SmallGolden + ".psdl"));
        golden[0] ^= 0xFF;

        FuzzExecution execution = Run(golden);

        Assert.IsNull(execution.Verdict.Primary);
        StringAssert.StartsWith(execution.Result.Outcome, "malformed@");
    }

    [TestMethod]
    [DataRow("PSDL Malformed at byte offset 0: the magic is wrong.", "malformed@0")]
    [DataRow("PSDL Malformed at byte offset 40: x.", "malformed@6")]
    [DataRow("PSDL UnsupportedVersion at byte offset 4: major version 2.", "unsupported-version@3")]
    [DataRow("PSDL Unsupported at byte offset 100: an unknown required section.", "unsupported@7")]
    [DataRow("PSDL Limit at byte offset 8: too many commands.", "limit@4")]
    [DataRow("PSDL Malformed at byte offset 99999999999999999999: x.", "malformed")]
    [DataRow("PSDL Unknown at byte offset 5: x.", "invalid")]
    [DataRow("PSDL Malformed", "invalid")]
    [DataRow("Something else entirely", "invalid")]
    [DataRow("", "invalid")]
    public void Outcome_NamesTheErrorClassAndTheBucketOfTheOffset(string message, string expected)
    {
        // The bucket of an offset is Engine.Bucket: 0 -> 0, 1 -> 1, 2 to 3 -> 2, 4 to 7 -> 3, 8 to 15 -> 4, and so on by powers of two (40 -> 6, 100 -> 7).
        Assert.AreEqual(expected, PsdlDecoderTarget.Outcome(message));
    }

    [TestMethod]
    public void Outcome_IsAFixedSetOfLabelsWhateverTheMessageSays()
    {
        string label = PsdlDecoderTarget.Outcome(string.Create(CultureInfo.InvariantCulture, $"PSDL Malformed at byte offset 12: {new string('x', 5000)}."));

        Assert.AreEqual("malformed@" + Engine.Bucket(12).ToString(CultureInfo.InvariantCulture), label);
    }

    // ------------------------------------------------------------------ the campaign

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void TenThousandSeededMutations_RunWithinThirtySecondsWithNoOtherExceptionType()
    {
        IFuzzTarget target = Target();
        var stopwatch = Stopwatch.StartNew();

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261211, MaxInputs = 10_000, MaxDuration = TimeSpan.FromSeconds(30) });

        stopwatch.Stop();
        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThanOrEqualTo(10_000L, result.Executions, $"The campaign stopped after {result.Executions} inputs ({result.StopReason}).");
        Assert.IsLessThan(TimeSpan.FromSeconds(30), stopwatch.Elapsed);
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The campaign found no new behaviour.");
    }
}
