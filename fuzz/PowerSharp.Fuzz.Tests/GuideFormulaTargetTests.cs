// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Seeds;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz target of guide formulas (T09.17.04, TR-SHP-011, FR-SHP-308): the seeds, lists of guides whose number is known from the text, the damaged lists, a list over the guide limit, and a short
/// seeded campaign. The lists are written by hand from ECMA-376 Part 1 section 20.1.9.11 and spec 09 section 6.5.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SHP-011")]
[Requirement("FR-SHP-308")]
public sealed class GuideFormulaTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("guide-formula", out IFuzzTarget? target), "The target 'guide-formula' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string text)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.UTF8.GetBytes(text), scope);
    }

    [TestMethod]
    public void CreateDefault_RegistersTheTargetOnce()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Text, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
        Assert.AreEqual(1, TargetRegistry.CreateDefault().Targets.Count(static t => string.Equals(t.Name, "guide-formula", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Seeds_AndTinyInputs_PassTheOracle()
    {
        IFuzzTarget target = Target();
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[3], new byte[4096]];

        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    public void TheSeedCorpusOfThePresets_PassesTheOracle()
    {
        string? root = SeedCorpus.FindDefaultRoot();
        Assert.IsNotNull(root, "fuzz/seeds was not found.");
        IReadOnlyList<ReadOnlyMemory<byte>> seeds = SeedCorpus.Load(SeedCorpus.GetDirectory(root, "guide-formula"));

        Assert.IsGreaterThan(5, seeds.Count);
        foreach (ReadOnlyMemory<byte> seed in seeds)
        {
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}: {Encoding.UTF8.GetString(seed.Span)}");
        }
    }

    [TestMethod]
    public void OneFormula_IsOneGuide()
    {
        FuzzRunResult result = Run("*/ w 1 2");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(1, result.Elements);
    }

    [TestMethod]
    public void AdjustValuesAndNamedGuides_AreCounted()
    {
        // Two adjust values and three guides, one of them named by its position: 5.
        FuzzRunResult result = Run("@adj val 25000\n@adj2 val 1\nx1 */ w adj 100000\nval 7\r\ny1 +- x1 adj2 0\n");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(5, result.Elements);
    }

    [TestMethod]
    public void TextWithoutAFormula_IsASyntaxError()
    {
        Assert.AreEqual(TextInput.SyntaxError, Run(string.Empty).Outcome);
        Assert.AreEqual(TextInput.SyntaxError, Run("nope 1 2").Outcome);
        Assert.AreEqual(TextInput.SyntaxError, Run("*/ w 1").Outcome);
        Assert.AreEqual(TextInput.SyntaxError, Run("val 1099511627777").Outcome);
        Assert.AreEqual(TextInput.SyntaxError, Run("x1\ny1 val").Outcome);
    }

    [TestMethod]
    public void ALineThatDoesNotParse_IsLeftOutAndTheOthersAreEvaluated()
    {
        FuzzRunResult result = Run("x1 val 1\nbroken line here\ny1 +- x1 1 0");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(2, result.Elements);
    }

    [TestMethod]
    [DataRow("g1 +- g2 0 0\ng2 +- g1 0 0", DisplayName = "a cycle is a forward reference")]
    [DataRow("g +- g 1 0", DisplayName = "a guide that names itself")]
    [DataRow("@a1 val 5\n@a2 +- a1 0 0", DisplayName = "an adjust value that names an adjust value")]
    [DataRow("x */ nowhere 1 1", DisplayName = "an unknown name")]
    [DataRow("x val 1\nx +- x 1 0\nx +- later 0 0\nlater val 2", DisplayName = "a name defined more than once")]
    public void InvalidReferences_EvaluateToZeroWithPS0907_AndPassTheTarget(string guides)
    {
        // The target compares PS0907 and the value 0 with its own scope rules (FR-SHP-118, FR-SHP-120); a difference throws.
        FuzzRunResult result = Run(guides);

        Assert.AreEqual(TextInput.Ok, result.Outcome);
    }

    [TestMethod]
    [DataRow("x */ 1099511627776 1099511627776 1\ny */ x x x\nz */ y y y\nw */ z z z", DisplayName = "overflow to infinity")]
    [DataRow("a +/ 1 1 0\nb */ 5 5 0\nc sqrt -1\nd at2 0 0\ne mod 0 0 0\nf ?: 0 a b", DisplayName = "division by zero and a root of a negative number")]
    public void ValuesThatAreNotFinite_DropThePathAndReportIt(string guides)
    {
        // A guide that is not finite flows on; the path through the guides is dropped with PS0910 (FR-SHP-139), which the target checks on every size.
        FuzzRunResult result = Run(guides);

        Assert.AreEqual(TextInput.Ok, result.Outcome);
    }

    [TestMethod]
    public void MoreGuidesThanTheLimit_EvaluateAsEmptyGeometry()
    {
        // The limit of the run is MaxGeometryGuides (1,000 for untrusted input); the 1,201 guides are not evaluated, the geometry is empty and PS0907 is reported (FR-SHP-303).
        var guides = new StringBuilder();
        for (int i = 0; i <= 1200; i++)
        {
            _ = guides.Append('g').Append(i).Append(" val ").Append(i).Append('\n');
        }

        FuzzRunResult result = Run(guides.ToString());

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(1201, result.Elements);
    }

    [TestMethod]
    public void TheSameInput_GivesTheSameDigest()
    {
        FuzzRunResult first = Run("@adj val 50000\nx1 */ ss adj 100000\ny1 at2 x1 adj");
        FuzzRunResult second = Run("@adj val 50000\nx1 */ ss adj 100000\ny1 at2 x1 adj");

        Assert.IsNotNull(first.Digest);
        Assert.AreEqual(first.Digest, second.Digest);
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus()
    {
        IFuzzTarget target = Target();

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261218, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The target found no new behaviour in 1,500 inputs.");
    }
}
