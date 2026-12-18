// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// T21.18.02 (TR-PPTX-012): the nightly job of the PPTX reader stores findings after the campaign minimized them. A bug is planted in a target of the PPTX input
/// format (a part name that leaves the package), hidden in a whole seed package, and the minimizer of the campaign must reduce the finding to that part alone with
/// the stack signature of the finding, the way the nightly job stores it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PPTX-012")]
public sealed class PptxFindingMinimizationTests
{
    private static readonly DateTimeOffset s_seen = new(2026, 12, 18, 2, 0, 0, TimeSpan.Zero);

    private static byte[] PackageWithTraversalPart()
    {
        // The package with markup compatibility blocks: a presentation, a master, a layout and a slide, plus one part whose name leaves the package.
        PptxPackage package = PptxPackage.TryParse(PptxSeedPackages.Templates[1].Span) ?? throw new InvalidOperationException("The seed package does not parse.");
        package.Entries.Insert(2, PptxPackage.Create("ppt/../outside.xml", Encoding.UTF8.GetBytes("<p:x xmlns:p=\"urn:p\"/>")));
        return package.Write(FuzzCampaignOptions.DefaultMaxInputLength) ?? throw new InvalidOperationException("The package does not fit the limit.");
    }

    [TestMethod]
    public void PlantedBugInASeedPackage_IsMinimizedToThePlantedPart_WithTheSameSignature()
    {
        var target = new PlantedPptxBugTarget();
        byte[] input = PackageWithTraversalPart();
        FuzzExecution execution = Engine.RunInput(target, input);
        Assert.IsNotNull(execution.Verdict.Primary, "The planted bug must show in the package.");
        var finding = Finding.Create(target.Name, execution.Verdict.Primary, input, 1, Engine.EngineName, Engine.EngineVersion, s_seen);

        MinimizationResult result = Minimizer.Minimize(target, finding, new MinimizerOptions { MaxExecutions = 3000 });

        Assert.IsTrue(result.Reproduced);
        FuzzExecution again = Engine.RunInput(target, result.Minimized.Span);
        Assert.IsNotNull(again.Verdict.Primary, "The minimized package no longer fails.");
        Assert.AreEqual(finding.Signature.Hash, again.Verdict.Primary.Signature.Hash);
        ZipFacts facts = ZipFacts.TryRead(result.Minimized.Span)!;
        Assert.HasCount(1, facts.Entries, "Only the planted part is left.");
        StringAssert.Contains(facts.Entries[0].NameText, "../", StringComparison.Ordinal);
        Assert.IsLessThan(input.Length / 4, result.Minimized.Length, $"{input.Length} bytes became {result.Minimized.Length}.");
        Assert.AreEqual("zip-entries", result.Steps[0].Pass, "The parts come off before any byte.");
    }

    [TestMethod]
    public void PlantedBug_IsMinimizedTheSameWay_EveryTime()
    {
        var target = new PlantedPptxBugTarget();
        byte[] input = PackageWithTraversalPart();
        FuzzExecution execution = Engine.RunInput(target, input);
        Assert.IsNotNull(execution.Verdict.Primary);
        var finding = Finding.Create(target.Name, execution.Verdict.Primary, input, 1, Engine.EngineName, Engine.EngineVersion, s_seen);

        MinimizationResult first = Minimizer.Minimize(target, finding, new MinimizerOptions { MaxExecutions = 3000 });
        MinimizationResult second = Minimizer.Minimize(target, finding, new MinimizerOptions { MaxExecutions = 3000 });

        CollectionAssert.AreEqual(first.Minimized.ToArray(), second.Minimized.ToArray());
    }

    /// <summary>A target of the PPTX format that fails for a part whose name leaves the package, like a reader that joins the name to a folder.</summary>
    private sealed class PlantedPptxBugTarget : IFuzzTarget
    {
        public string Name => "planted-pptx";

        public FuzzInputFormat InputFormat => FuzzInputFormat.Pptx;

        public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => PptxSeedPackages.Templates;

        public IReadOnlyList<string> Dictionary => [];

        public bool CheckDeterminism => false;

        public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
        {
            var facts = ZipFacts.TryRead(input);
            if (facts is null)
            {
                return new FuzzRunResult(0, "invalid");
            }

            if (facts.Entries.Any(static entry => entry.NameText.Contains("../", StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("planted pptx bug: part name outside the package");
            }

            return new FuzzRunResult(facts.Entries.Count, "ok");
        }
    }
}
