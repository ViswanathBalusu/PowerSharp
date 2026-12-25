// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the LaTeX fuzz target (T19.22.03, FR-MTH-231, FR-MTH-233, TR-MTH-009): its seeds, inputs that the parser refuses and a short seeded campaign.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-231")]
[Requirement("FR-MTH-233")]
[Requirement("TR-MTH-009")]
public sealed class LatexTargetTests
{
    [TestMethod]
    public void EverySeed_IsAFormula_ThatComesBack()
    {
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            string text = Encoding.UTF8.GetString(seed.Span);

            FuzzRunResult result = Run(text);

            Assert.AreEqual(TextInput.Ok, result.Outcome, text);
            Assert.IsGreaterThan(0, result.Elements, text);
        }
    }

    [TestMethod]
    [DataRow(@"\frac{a}{")]
    [DataRow(@"\newcommand{\x}{y}")]
    [DataRow(@"\left(a")]
    public void ARefusedFormula_EndsTheRun(string latex)
    {
        Assert.StartsWith(TextInput.SyntaxError, Run(latex).Outcome!);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void AShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261224, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static finding => finding.Kind + " " + finding.Message).ToArray());
    }

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("latex", out IFuzzTarget? target), "The target 'latex' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string latex)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.UTF8.GetBytes(latex), scope);
    }
}
