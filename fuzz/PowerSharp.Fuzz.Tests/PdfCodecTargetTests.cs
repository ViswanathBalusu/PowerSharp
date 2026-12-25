// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the fuzz targets of the image decoders of the PDF import (S31.10, NFR-NFR-170, TR-IMP-010).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-010")]
public sealed class PdfCodecTargetTests
{
    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");
        return target;
    }

    [TestMethod]
    [DataRow("pdf-jbig2")]
    [DataRow("pdf-jpx")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Seeds_DecodeCompletely(string name)
    {
        foreach (ReadOnlyMemory<byte> seed in Target(name).Seeds)
        {
            using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
            Assert.AreEqual("ok-complete-samples", Target(name).Run(seed.Span, scope).Outcome);
            Assert.IsNull(Engine.RunInput(Target(name), seed.Span).Verdict.Primary);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [DataRow("pdf-jbig2")]
    [DataRow("pdf-jpx")]
    public void ShortCampaign_FindsNothing(string name)
    {
        FuzzCampaignResult result = new Engine().Run(Target(name), new FuzzCampaignOptions { Seed = 20261223, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static f => $"{f.Kind} {f.Message}")));
        Assert.IsGreaterThan(Target(name).Seeds.Count, result.Corpus.Count);
    }
}
