// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Fuzz.Diagrams;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>The four SmartArt targets (T18.27.05): their seeds reach what they are meant for, and a short campaign finds nothing.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SMA-012")]
public sealed class SmartArtTargetTests
{
    [TestMethod]
    [DataRow("smartart-data", 4)]
    [DataRow("smartart-definition", 9)]
    [DataRow("smartart-drawing", 3)]
    [DataRow("smartart-engine", 6)]
    public void Seeds_AreReadAndPassTheOracle(string name, int seeds)
    {
        IFuzzTarget target = Target(name);
        Assert.HasCount(seeds, target.Seeds);

        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            FuzzExecution execution = Engine.RunInput(target, seed.Span);
            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}: {Encoding.UTF8.GetString(seed.Span)}");
            string? outcome = Run(target, seed.Span).Outcome;
            Assert.IsFalse(outcome is SmartArtFuzz.Opaque or "no-drawing" or "unreadable" or "xml-error" or "not-built", outcome + ": " + Encoding.UTF8.GetString(seed.Span));
        }
    }

    [TestMethod]
    public void EngineSeeds_GiveShapes()
    {
        IFuzzTarget target = Target("smartart-engine");

        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            Assert.IsGreaterThan(1, Run(target, seed.Span).Elements, Encoding.UTF8.GetString(seed.Span));
        }
    }

    [TestMethod]
    [DataRow("smartart-data")]
    [DataRow("smartart-definition")]
    [DataRow("smartart-drawing")]
    [DataRow("smartart-engine")]
    public void DamagedParts_PassTheOracle(string name)
    {
        IFuzzTarget target = Target(name);

        foreach (string input in (string[])["", "<", "<dgm:dataModel/>", "<x/>", Encoding.UTF8.GetString(target.Seeds[0].Span)[..200]])
        {
            FuzzExecution execution = Engine.RunInput(target, Encoding.UTF8.GetBytes(input));
            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}: {input}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("smartart-data")]
    [DataRow("smartart-definition")]
    [DataRow("smartart-drawing")]
    [DataRow("smartart-engine")]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus(string name)
    {
        IFuzzTarget target = Target(name);

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261225, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.AreEqual(string.Empty, string.Join('\n', result.Findings.Select(static finding => $"{finding.Kind} {finding.Message}: {Encoding.UTF8.GetString(finding.Input.Span)}")));
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The target found no new behaviour.");
    }

    // The seeds of what the targets found, named by the first 16 digits of their SHA-256.
    [TestMethod]
    [DataRow("smartart-data")]
    [DataRow("smartart-drawing")]
    public void RegressionSeeds_PassTheOracle(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory);
        string[] files = Directory.GetFiles(Path.Combine(directory.FullName, "fuzz", "SmartArt", "seeds", name), "*.bin");
        Assert.IsNotEmpty(files);
        foreach (string file in files)
        {
            byte[] seed = File.ReadAllBytes(file);
            Assert.AreEqual(Convert.ToHexStringLower(SHA256.HashData(seed))[..16], Path.GetFileNameWithoutExtension(file));
            FuzzExecution execution = Engine.RunInput(Target(name), seed);
            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}: {file}");
        }
    }

    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), name);
        return target;
    }

    private static FuzzRunResult Run(IFuzzTarget target, ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return target.Run(input, scope);
    }
}
