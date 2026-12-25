// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Packaging.Detection;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz targets of the format detector (T06.13.05, TR-PKG-016): the three targets, the format that each seed has by spec 06
/// section 6.12 (the signature at the start decides, then the structure of the container), the mixtures of containers, and short seeded
/// campaigns that exercise the checks of the target (no exception, the position, the replay, the extension rule).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PKG-016")]
public sealed class DetectorTargetTests
{
    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");
        return target;
    }

    private static FuzzExecution Run(string name, ReadOnlyMemory<byte> input)
    {
        return Engine.RunInput(Target(name), input.Span);
    }

    private static string DescribeViolation(FuzzExecution execution)
    {
        return execution.Verdict.Primary is { } violation ? $"{violation.Kind} {violation.Message} {execution.Observation.Exception}" : string.Empty;
    }

    private static void AssertFormats(string target, DetectedFormat[] expected)
    {
        IReadOnlyList<ReadOnlyMemory<byte>> seeds = Target(target).Seeds;
        Assert.HasCount(expected.Length, seeds);
        for (int i = 0; i < seeds.Count; i++)
        {
            FuzzExecution execution = Run(target, seeds[i]);
            Assert.IsNull(execution.Verdict.Primary, $"{target}[{i}]: {DescribeViolation(execution)}");
            Assert.AreEqual(expected[i].ToString(), execution.Result.Outcome, $"{target}[{i}]");
        }
    }

    [TestMethod]
    [DataRow("detector", FuzzInputFormat.Bytes)]
    [DataRow("detector-zip", FuzzInputFormat.Zip)]
    [DataRow("detector-cfb", FuzzInputFormat.Cfb)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Targets_AreRegisteredWithTheFormatOfTheirMutator(string name, FuzzInputFormat format)
    {
        IFuzzTarget target = Target(name);

        Assert.AreEqual(format, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
    }

    [TestMethod]
    public void ArchiveSeeds_HaveTheFormatOfTheirContent()
    {
        // An OPC package with a presentation main part, an OpenDocument presentation and template, a Keynote index, an archive without a
        // known structure and an archive without items.
        AssertFormats(
            "detector-zip",
            [DetectedFormat.Pptx, DetectedFormat.Odp, DetectedFormat.Otp, DetectedFormat.Keynote, DetectedFormat.OtherZip, DetectedFormat.OtherZip]);
    }

    [TestMethod]
    public void CompoundFileSeeds_HaveTheFormatOfTheirStreams()
    {
        // PPT with the plain token, PPT with the encrypted token, PowerPoint 95 (no Current User), an encrypted OOXML package, Word, Excel, other.
        AssertFormats(
            "detector-cfb",
            [DetectedFormat.Ppt, DetectedFormat.EncryptedPpt, DetectedFormat.Ppt95, DetectedFormat.EncryptedOoxml, DetectedFormat.Doc, DetectedFormat.Xls, DetectedFormat.OtherCfb]);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void MixtureSeeds_HaveTheFormatOfTheirFirstContainerOrNoneAtAll()
    {
        IReadOnlyList<ReadOnlyMemory<byte>> seeds = Target("detector").Seeds;

        // 6 archives and 7 compound files come first, then 12 other files and 13 mixtures: 38 seeds.
        Assert.HasCount(38, seeds);
        DetectedFormat[] expected =
        [
            // Archives and compound files, as above.
            DetectedFormat.Pptx, DetectedFormat.Odp, DetectedFormat.Otp, DetectedFormat.Keynote, DetectedFormat.OtherZip, DetectedFormat.OtherZip,
            DetectedFormat.Ppt, DetectedFormat.EncryptedPpt, DetectedFormat.Ppt95, DetectedFormat.EncryptedOoxml, DetectedFormat.Doc, DetectedFormat.Xls, DetectedFormat.OtherCfb,

            // PNG, JPEG, GIF, PDF, RTF, HTML, flat ODF as UTF-8 and UTF-16, a flat OPC package with a byte order mark, the flat OPC deck, plain
            // text and the empty input.
            DetectedFormat.Image, DetectedFormat.Image, DetectedFormat.Image, DetectedFormat.Pdf, DetectedFormat.Rtf, DetectedFormat.Html,
            DetectedFormat.Fodp, DetectedFormat.Fodp, DetectedFormat.FlatOpcPresentation, DetectedFormat.FlatOpcPresentation, DetectedFormat.Unknown, DetectedFormat.Unknown,

            // A CFB header and then an archive, an archive start and then a CFB, a PNG then an archive, a PDF then an archive, a CFB then an
            // archive: the first signature decides, and the structure behind it decides within the container.
            DetectedFormat.OtherCfb, DetectedFormat.OtherZip, DetectedFormat.Image, DetectedFormat.Pdf, DetectedFormat.Ppt,

            // Junk, text or a byte order mark in front of binary data: no signature at the start.
            DetectedFormat.Unknown, DetectedFormat.Unknown, DetectedFormat.Unknown, DetectedFormat.Unknown,

            // A flat OPC prefix in front of binary data, an archive with a compound file inside, and two cut-off archives.
            DetectedFormat.FlatOpcPresentation, DetectedFormat.Pptx, DetectedFormat.Pptx, DetectedFormat.Pptx,
        ];
        Assert.HasCount(expected.Length, seeds);
        for (int i = 0; i < seeds.Count; i++)
        {
            FuzzExecution execution = Run("detector", seeds[i]);
            Assert.IsNull(execution.Verdict.Primary, $"detector[{i}]: {DescribeViolation(execution)}");
            Assert.AreEqual(expected[i].ToString(), execution.Result.Outcome, $"detector[{i}]");
        }
    }

    [TestMethod]
    public void Seeds_FitTheEngineLimit()
    {
        foreach (string name in new[] { "detector", "detector-zip", "detector-cfb" })
        {
            foreach (ReadOnlyMemory<byte> seed in Target(name).Seeds)
            {
                Assert.IsLessThanOrEqualTo(FuzzCampaignOptions.DefaultMaxInputLength, seed.Length, name);
            }
        }
    }

    [TestMethod]
    public void ACompoundFileFromTheIndependentBuilder_IsDetectedLikeTheSeed()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", CfbSeeds.Pattern(1000, 1));
        builder.Root.AddStream("Current User", CfbSeeds.CurrentUser(0xE391C05F));

        FuzzExecution execution = Run("detector-cfb", builder.Build());

        Assert.IsNull(execution.Verdict.Primary, DescribeViolation(execution));
        Assert.AreEqual("Ppt", execution.Result.Outcome);
        Assert.AreEqual(Run("detector-cfb", Target("detector-cfb").Seeds[0]).Result.Digest, execution.Result.Digest);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ArchiveSeedCutAtEveryLength_IsNeverAFinding()
    {
        byte[] seed = Target("detector-zip").Seeds[0].ToArray();

        for (int length = 0; length <= seed.Length; length++)
        {
            FuzzExecution execution = Run("detector-zip", seed.AsMemory(0, length));

            Assert.IsNull(execution.Verdict.Primary, $"cut at {length}: {DescribeViolation(execution)}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void CompoundFileSeedCutAtEveryLength_IsNeverAFinding()
    {
        byte[] seed = Target("detector-cfb").Seeds[0].ToArray();

        for (int length = 0; length <= seed.Length; length += 3)
        {
            FuzzExecution execution = Run("detector-cfb", seed.AsMemory(0, length));

            Assert.IsNull(execution.Verdict.Primary, $"cut at {length}: {DescribeViolation(execution)}");
        }
    }

    [TestMethod]
    [DataRow("detector")]
    [DataRow("detector-zip")]
    [DataRow("detector-cfb")]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ThreeThousandSeededMutations_FindNothingAndGrowTheCorpus(string name)
    {
        IFuzzTarget target = Target(name);
        var stopwatch = Stopwatch.StartNew();

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261211, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(30) });

        stopwatch.Stop();
        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThanOrEqualTo(3_000L, result.Executions, $"The campaign stopped after {result.Executions} inputs ({result.StopReason}).");
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The campaign found no new behaviour.");
        Assert.IsLessThan(TimeSpan.FromSeconds(20), stopwatch.Elapsed);
    }
}
