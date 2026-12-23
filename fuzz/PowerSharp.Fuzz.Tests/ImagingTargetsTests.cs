// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the imaging fuzz targets (TR-IMG-017, T14.27.01 to T14.27.03): their seeds are inputs that decode, and nesting is bounded.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-017")]
public sealed class ImagingTargetsTests
{
    [TestMethod]
    [DataRow("image-png")]
    [DataRow("image-jpeg")]
    [DataRow("image-gif")]
    [DataRow("image-bmp")]
    [DataRow("image-tiff")]
    [DataRow("image-ico")]
    [DataRow("image-webp")]
    [DataRow("image-sniffer")]
    [DataRow("icc")]
    [DataRow("metafile-emf")]
    [DataRow("metafile-emfplus")]
    [DataRow("metafile-wmf")]
    [DataRow("svg")]
    public void EverySeed_IsAccepted(string name)
    {
        IFuzzTarget target = Target(name);

        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            FuzzRunResult result = Run(target, seed.Span);

            Assert.IsGreaterThan(0, result.Elements, result.Outcome);
        }
    }

    [TestMethod]
    public void EverySeedOfTheSnifferCampaign_IsRecognized()
    {
        var sniffer = new SnifferTarget();

        foreach (ReadOnlyMemory<byte> seed in sniffer.Seeds)
        {
            Assert.AreNotEqual("unknown", Run(sniffer, seed.Span).Outcome, Convert.ToHexString(seed.Span[..Math.Min(40, seed.Length)]));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-703")]
    public void MetafilesInsideEachOther_EndWithoutRunningDeeperThanTheLimit()
    {
        FuzzRunResult result = Run(Target("metafile-emfplus"), MetafileFormatTarget.Nested(64));

        Assert.IsGreaterThan(0, result.Elements, result.Outcome);
    }

    [TestMethod]
    [Requirement("FR-IMG-703")]
    public void DeeplyNestedAndExpandingSvg_IsRefusedOrCut_WithoutCrashing()
    {
        const string Ns = "xmlns='http://www.w3.org/2000/svg'";
        string deep = $"<svg {Ns}>" + string.Concat(Enumerable.Repeat("<g>", 100_000)) + string.Concat(Enumerable.Repeat("</g>", 100_000)) + "</svg>";
        string bomb = $"<svg {Ns} width='9' height='9'><defs><rect id='u0' width='1' height='1'/>" + string.Concat(Enumerable.Range(1, 40).Select(
            static i => FormattableString.Invariant($"<g id='u{i}'><use href='#u{i - 1}'/><use href='#u{i - 1}'/></g>"))) + "</defs><use href='#u40'/></svg>";

        foreach (string document in new[] { deep, bomb })
        {
            FuzzExecution execution = Engine.RunInput(Target("svg"), System.Text.Encoding.UTF8.GetBytes(document));

            Assert.IsNull(execution.Verdict.Primary);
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
