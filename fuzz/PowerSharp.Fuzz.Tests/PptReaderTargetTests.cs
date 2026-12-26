// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Ppt;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz target of the PPT reader and of its mutator (T22.27.02, TR-PPT-007): what it reads from the seed files, that a mutated file is still one that the reader gets into, and
/// the smoke run, which must find nothing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PPT-007")]
[Requirement("FR-PPT-436")]
public sealed class PptReaderTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("ppt-reader", out IFuzzTarget? target), "The target 'ppt-reader' is not registered.");
        return target;
    }

    private static MutationContext Context(long seed)
    {
        return new MutationContext(new FuzzRandom(seed), PptSeedFiles.MaxLength, []);
    }

    private static FuzzRunResult Run(ReadOnlyMemory<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(input.Span, scope);
    }

    [TestMethod]
    public void TheSeeds_AreReadToTheEnd_WithoutARepair()
    {
        IFuzzTarget target = Target();
        Assert.AreEqual(FuzzInputFormat.Ppt, target.InputFormat);
        Assert.IsGreaterThan(FuzzCampaignOptions.DefaultMaxInputLength, target.RequiredInputLength);
        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            FuzzExecution execution = Engine.RunInput(target, seed.Span);
            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
            Assert.IsNull(execution.Observation.Exception);
            Assert.AreEqual(TextInput.Ok, Run(seed).Outcome);
            Assert.IsLessThanOrEqualTo(target.RequiredInputLength, seed.Length);
        }

        // The first and the last seed are one deck, without and with the records of PowerPoint 2007; those must not change what is read.
        string?[] digests = [.. target.Seeds.Select(static seed => Run(seed).Digest)];
        Assert.AreEqual(digests[0], digests[^1]);
        Assert.HasCount(digests.Length - 1, digests[..^1].Distinct(StringComparer.Ordinal).ToArray());
        Assert.IsFalse(target.Seeds[0].Span.SequenceEqual(target.Seeds[^1].Span));
    }

    [TestMethod]
    public void TheModel_FindsTheEditsTheObjectsAndTheCompressedData()
    {
        PptFileModel[] models = [.. Target().Seeds.Select(static seed => PptFileModel.TryCreate(seed.Span)!)];

        foreach (PptFileModel model in models)
        {
            Assert.HasCount(1, model.UserEdits());
            Assert.IsGreaterThan(3, model.PersistOffsets().Count);
            Assert.IsNotNull(model.Find(PptFileModel.SummaryName));
        }

        Assert.IsTrue(models[1].PickZlib(new FuzzRandom(1))!.Value.IsPicture, "The metafiles are compressed.");
        Assert.IsFalse(models[2].PickZlib(new FuzzRandom(1))!.Value.IsPicture, "The embedded storage is compressed.");
        Assert.IsNull(PptFileModel.TryCreate([1, 2, 3]));
    }

    [TestMethod]
    public void ReplacedCompressedData_LeavesAFileThatIsRead()
    {
        foreach (int index in (int[])[1, 2])
        {
            ReadOnlyMemory<byte> seed = Target().Seeds[index];
            PptFileModel model = PptFileModel.TryCreate(seed.Span)!;
            PptFileModel.ZlibData data = model.PickZlib(new FuzzRandom(3))!.Value;
            byte[] content = PptFileModel.Inflate(model.Read(data));
            byte[] longer;
            using (var output = new MemoryStream())
            {
                using (var zlib = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.NoCompression, leaveOpen: true))
                {
                    zlib.Write(content);
                }

                longer = output.ToArray();
            }

            Assert.AreNotEqual(data.End - data.Start, longer.Length);
            model.ReplaceZlib(data, longer, (uint)content.Length);

            Assert.AreEqual(Run(seed).Digest, Run(model.Write()).Digest, "Data of another length moves what is behind it, and the reader finds everything again.");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Mutations_AreDeterministic_KeepTheInput_AndMostFilesAreStillRead()
    {
        var mutator = new PptFileMutator();
        IFuzzTarget target = Target();
        int read = 0;
        const int Rounds = 400;
        for (int i = 0; i < Rounds; i++)
        {
            byte[] seed = target.Seeds[i % target.Seeds.Count].ToArray();
            byte[] copy = [.. seed];
            byte[] mutated = mutator.Mutate(seed, Context(i));

            CollectionAssert.AreEqual(copy, seed);
            Assert.IsLessThanOrEqualTo(PptSeedFiles.MaxLength, mutated.Length);
            CollectionAssert.AreEqual(mutated, mutator.Mutate(seed, Context(i)));
            read += Engine.RunInput(target, mutated).Observation.Exception is null ? 1 : 0;
        }

        Assert.IsGreaterThan(Rounds / 2, read, "The mutations do not get behind the first checks.");
        Assert.IsTrue(Enum.GetValues<FuzzInputFormat>().All(format => mutator.AppliesTo(format) == (format == FuzzInputFormat.Ppt)));
    }

    [TestMethod]
    public void TheCampaign_UsesTheLengthThatTheTargetNeeds()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 5, MaxInputs = 20, MaxInputLength = 16 });

        Assert.IsGreaterThan(FuzzCampaignOptions.DefaultMaxInputLength, result.Corpus.Max(static input => input.Length));
        Assert.AreEqual(PptSeedFiles.MaxLength, new Seeds.SeededTarget(Target(), []).RequiredInputLength);
    }

    [TestMethod]
    [Requirement("FR-TST-218")]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SmokeRun_FindsNothing()
    {
        IFuzzTarget target = Target();
        var stopwatch = Stopwatch.StartNew();
        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261225, MaxInputs = 2_000, MaxDuration = TimeSpan.FromMinutes(10) });

        Assert.IsEmpty(result.Findings.Select(static finding => $"{finding.Kind} {finding.Message}").ToArray());
        Assert.AreEqual(CampaignStopReason.InputLimit, result.StopReason, $"The run stopped after {result.Executions} inputs in {stopwatch.Elapsed}.");
        Assert.IsGreaterThan(target.Seeds.Count + 50, result.Corpus.Count, "The target found little new behaviour.");
    }
}
