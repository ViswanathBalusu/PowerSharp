// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the PPTX reader fuzz target (T21.18.01, TR-PPTX-012): what it reads from the seed packages, how it answers damaged ones, and the smoke run of 10,000 inputs
/// that mutates the seed packages with <see cref="PptxPackageMutator"/> and must find nothing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PPTX-012")]
public sealed class PptxReaderTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("pptx-reader", out IFuzzTarget? target), "The target 'pptx-reader' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(byte[] input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(input, scope);
    }

    [TestMethod]
    public void CreateDefault_RegistersTheTarget_ForThePptxFormat()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Pptx, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
        Assert.HasCount(PptxSeedPackages.Templates.Count + 2, target.Seeds);
        Assert.IsTrue(target.Seeds.All(static seed => seed.Length <= FuzzCampaignOptions.DefaultMaxInputLength));
    }

    [TestMethod]
    public void Seeds_PassTheOracle()
    {
        IFuzzTarget target = Target();

        foreach (ReadOnlyMemory<byte> input in target.Seeds)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    public void SeedPackages_AreReadToTheEndOfEveryPart()
    {
        // Every seed has a presentation, a slide and the parts that the slide leads to: at least the four parts of the graph and the three that the load reads.
        HashSet<string> digests = [];
        foreach (ReadOnlyMemory<byte> seed in PptxSeedPackages.Templates)
        {
            FuzzRunResult result = Run(seed.ToArray());

            Assert.AreEqual(PptxReaderTarget.Ok, result.Outcome);
            Assert.IsGreaterThanOrEqualTo(7, result.Elements, $"{result.Elements} elements.");
            Assert.IsNotNull(result.Digest);
            _ = digests.Add(result.Digest);
        }

        // The Strict package reads as the Transitional one that it was made from: the reader maps the namespaces, so the two have the digest of one.
        Assert.HasCount(PptxSeedPackages.Templates.Count - 1, digests);
    }

    [TestMethod]
    [Requirement("FR-PPTX-034")]
    public void ADeckOfTwoSlides_IsReadWithSeveralThreadsToo()
    {
        FuzzRunResult result = Run(PptxSeedPackages.TwoSlides.ToArray());

        Assert.AreEqual(PptxReaderTarget.Ok, result.Outcome);
        Assert.IsLessThanOrEqualTo(FuzzCampaignOptions.DefaultMaxInputLength, PptxSeedPackages.TwoSlides.Length);

        // Two slides are the least that worker threads take; with one the target would never reach them.
        using var stream = new MemoryStream(PptxSeedPackages.TwoSlides.ToArray(), writable: false);
        using var deck = PowerSharp.Presentation.Load(stream);
        Assert.HasCount(2, deck.Slides);
        Assert.IsTrue(deck.Slides.All(static slide => slide.Notes is not null));
    }

    [TestMethod]
    public void TheRun_IsDeterministic_AndTheDigestSeesTheContent()
    {
        byte[] seed = PptxSeedPackages.Templates[1].ToArray();
        PptxPackage package = PptxPackage.TryParse(seed)!;
        ZipEntryModel slide = package.Find("ppt/slides/slide1.xml")!;
        byte[] content = PptxPackage.ContentOf(slide)!;
        PptxPackage.SetContent(slide, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(content).Replace(">Hello<", ">Hallo<", StringComparison.Ordinal)));
        byte[] changed = package.Write(4096)!;

        Assert.AreEqual(Run(seed).Digest, Run(seed).Digest);
        Assert.AreNotEqual(Run(seed).Digest, Run(changed).Digest);
    }

    [TestMethod]
    public void AMalformedSlide_IsAPartError_AndTheLoadGoesOn()
    {
        PptxPackage package = PptxPackage.TryParse(PptxSeedPackages.Templates[0].Span)!;
        PptxPackage.SetContent(package.Find("ppt/slides/slide1.xml")!, Encoding.UTF8.GetBytes("<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld>"));

        FuzzRunResult result = Run(package.Write(4096)!);

        Assert.AreEqual(PptxReaderTarget.PartError, result.Outcome);
    }

    [TestMethod]
    public void ASlideThatIsAnotherKindOfPart_IsAPartError()
    {
        PptxPackage package = PptxPackage.TryParse(PptxSeedPackages.Templates[0].Span)!;
        PptxPackage.SetContent(package.Find("ppt/slides/slide1.xml")!, PptxPackage.ContentOf(package.Find("ppt/slideLayouts/slideLayout1.xml")!)!);

        Assert.AreEqual(PptxReaderTarget.PartError, Run(package.Write(4096)!).Outcome);
    }

    [TestMethod]
    public void DamagedPackages_EndInAnAcceptedException_NotInAFinding()
    {
        IFuzzTarget target = Target();
        PptxPackage noMain = PptxPackage.TryParse(PptxSeedPackages.Templates[0].Span)!;
        _ = noMain.Entries.Remove(noMain.Find("_rels/.rels")!);
        PptxPackage wrongRoot = PptxPackage.TryParse(PptxSeedPackages.Templates[0].Span)!;
        PptxPackage.SetContent(wrongRoot.Find("ppt/presentation.xml")!, "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>"u8.ToArray());
        PptxPackage otherDocument = PptxPackage.TryParse(PptxSeedPackages.Templates[0].Span)!;
        PptxPackage.SetContent(otherDocument.Find(PptxPackage.ContentTypesName)!, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(PptxPackage.ContentOf(otherDocument.Find(PptxPackage.ContentTypesName)!)!)
            .Replace("presentationml.presentation.main+xml", "wordprocessingml.document.main+xml", StringComparison.Ordinal)));
        byte[][] inputs = [[], [0x50, 0x4B, 0x05, 0x06], new byte[64], noMain.Write(4096)!, wrongRoot.Write(4096)!, otherDocument.Write(4096)!];

        foreach (byte[] input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }

        Assert.IsNotNull(Engine.RunInput(target, inputs[3]).Observation.Exception, "A package with no main part is refused.");
        Assert.IsNotNull(Engine.RunInput(target, inputs[5]).Observation.Exception, "A package of another kind of document is refused.");
    }

    [TestMethod]
    [Requirement("FR-TST-218")]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SmokeRun_10000Inputs_FindsNothing_AndEveryFamilyOfMutationRuns()
    {
        IFuzzTarget target = Target();
        var counting = new CountingMutators();

        var stopwatch = Stopwatch.StartNew();
        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261218, MaxInputs = 10_000, MaxDuration = TimeSpan.FromMinutes(10), Mutators = counting.Mutators });
        stopwatch.Stop();

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.AreEqual(CampaignStopReason.InputLimit, result.StopReason, $"The run stopped after {result.Executions} inputs in {stopwatch.Elapsed}.");
        Assert.AreEqual(10_000, result.Executions);
        Assert.IsGreaterThan(target.Seeds.Count + 50, result.Corpus.Count, "The target found little new behaviour in 10,000 inputs.");
        Assert.IsGreaterThan(5_000, counting.Calls, "The PPTX mutator ran for most inputs.");
    }

    /// <summary>The default mutators, with the PPTX mutator counted.</summary>
    private sealed class CountingMutators
    {
        private int _calls;

        public CountingMutators()
        {
            Mutators = [.. DefaultMutators.All.Select(mutator => mutator is PptxPackageMutator ? new Counted(mutator, () => _calls++) : mutator)];
        }

        public IReadOnlyList<IMutator> Mutators { get; }

        public int Calls => _calls;

        private sealed class Counted(IMutator inner, Action count) : IMutator
        {
            public string Name => inner.Name;

            public MutatorKind Kind => inner.Kind;

            public bool AppliesTo(FuzzInputFormat format)
            {
                return inner.AppliesTo(format);
            }

            public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
            {
                count();
                return inner.Mutate(input, context);
            }
        }
    }
}
