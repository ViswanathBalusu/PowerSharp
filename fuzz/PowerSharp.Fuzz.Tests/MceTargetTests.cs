// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the markup compatibility fuzz target (T06.13.03, FR-PKG-230 to FR-PKG-244, TR-PKG-016): the seeds, a document whose processed view and
/// preservation records are known, the damaged documents and a short seeded campaign.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PKG-016")]
public sealed class MceTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("mce", out IFuzzTarget? target), "The target 'mce' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string xml)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.UTF8.GetBytes(xml), scope);
    }

    [TestMethod]
    public void CreateDefault_RegistersTheMceTarget()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Xml, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
        Assert.IsGreaterThan(5, target.Seeds.Count);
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
    public void APlainDocument_HasNoPreservationRecords_AndItsNodesAreCounted()
    {
        // <root><plain a="1">text</plain></root>: root, plain, text, end plain, end root.
        FuzzRunResult result = Run("<root><plain a=\"1\">text</plain></root>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(5, result.Elements);
    }

    [TestMethod]
    public void DamagedDocuments_AreXmlErrors()
    {
        Assert.AreEqual("xml-error", Run("<root><open></root>").Outcome);
        Assert.AreEqual("xml-error", Run("<root xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:AlternateContent><mc:Choice Requires=\"u\"></mc:AlternateContent></root>").Outcome);
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus()
    {
        IFuzzTarget target = Target();

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261217, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The target found no new behaviour in 1,500 inputs.");
    }
}
