// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the PDF filter fuzz target (S31.04, NFR-NFR-170): the outcomes of known inputs, and the seeds, which pass the oracle.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-060")]
[Requirement("FR-IMP-073")]
public sealed class PdfFilterTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("pdf-filters", out IFuzzTarget? target), "The target 'pdf-filters' is not registered.");
        return target;
    }

    private static string? Outcome(string text)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.Latin1.GetBytes(text), scope).Outcome;
    }

    [TestMethod]
    public void Outcomes_SayWhatTheInputReached()
    {
        Assert.AreEqual("ok-complete-unknown", Outcome("<< /Filter /AHx >> 41>"));
        Assert.AreEqual("ok-partial-unknown", Outcome("<< /Filter /AHx >> 4x1>"));
        Assert.AreEqual("ok-unavailable-unknown", Outcome("<< /Filter /Secret >> 41>"));
        Assert.AreEqual("ok-unavailable-jpx", Outcome("<< /Filter /JPXDecode >> 41>"));
        Assert.AreEqual("ok-complete-ccittfax-samples", Outcome("<< /Filter /CCF /DecodeParms << /K -1 /Columns 8 /Rows 8 >> >> \u00FF"));
    }

    // A seed for each filter of ISO 32000-2 table 6, by its long or its short name (T31.23.02).
    [TestMethod]
    [Requirement("TR-IMP-010")]
    public void Seeds_NameEveryFilter()
    {
        string all = string.Join('\n', Target().Seeds.Select(static seed => Encoding.Latin1.GetString(seed.Span)));
        foreach (string[] names in (string[][])
            [["/ASCIIHexDecode", "/AHx"], ["/ASCII85Decode", "/A85"], ["/LZWDecode", "/LZW"], ["/FlateDecode", "/Fl"], ["/RunLengthDecode", "/RL"], ["/CCITTFaxDecode", "/CCF"], ["/JBIG2Decode"], ["/DCTDecode", "/DCT"], ["/JPXDecode"], ["/Crypt"]])
        {
            Assert.IsTrue(names.Any(name => all.Contains(name, StringComparison.Ordinal)), "No seed has the filter " + names[0]);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void BuiltInSeeds_PassTheOracle()
    {
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261222, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static f => $"{f.Kind} {f.Message}")));
        Assert.IsGreaterThan(Target().Seeds.Count, result.Corpus.Count);
    }
}
