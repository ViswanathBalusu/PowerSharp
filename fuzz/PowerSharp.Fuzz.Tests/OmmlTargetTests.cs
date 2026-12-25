// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the Office Math fuzz target (T19.22.02, FR-MTH-233, TR-MTH-009): its seeds, inputs with a known number of equations and a short seeded campaign.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-233")]
[Requirement("TR-MTH-009")]
public sealed class OmmlTargetTests
{
    private const string Zone = "<a14:m><m:oMath><m:r><m:t>x</m:t></m:r></m:oMath></a14:m>";

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void EverySeed_IsAnEquation_ThatComesBack()
    {
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            string text = Encoding.UTF8.GetString(seed.Span);

            FuzzRunResult result = Run(text);

            Assert.AreEqual(TextInput.Ok, result.Outcome, text);
            Assert.AreEqual(1, result.Elements, text);
        }
    }

    [TestMethod]
    [DataRow(Zone + Zone, 2)]
    [DataRow("<a:r><a:t>x</a:t></a:r>", 0)]
    [DataRow("<a14:m><x:other/></a14:m>" + Zone, 1)]
    [DataRow("<a14:m mc:Ignorable=\"fz\"><fz:e xmlns:fz=\"urn:f\"/><m:oMath/></a14:m><a:r><a:t xmlns:fz=\"urn:f\" mc:Ignorable=\"fz\">x</a:t></a:r>", 1)]
    [DataRow("<a:r xmlns:fz=\"urn:f\" mc:Ignorable=\"fz\"><mc:AlternateContent><mc:Choice Requires=\"x\"><a:t>x<fz:e/></a:t></mc:Choice></mc:AlternateContent></a:r>", 0)]
    [DataRow("<a:r><a:t><mc:AlternateContent><mc:Fallback>x</mc:Fallback></mc:AlternateContent></a:t></a:r>", 0)]
    public void ARun_CountsTheEquations(string xml, int count)
    {
        FuzzRunResult result = Run(xml);

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(count, result.Elements);
    }

    [TestMethod]
    public void InputThatIsNotXml_EndsTheRun()
    {
        Assert.AreEqual("xml-error", Run("<a14:m><m:oMath>").Outcome);
    }

    [TestMethod]
    public void AShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261222, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static finding => finding.Kind + " " + finding.Message).ToArray());
    }

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("omml", out IFuzzTarget? target), "The target 'omml' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string xml)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.UTF8.GetBytes(xml), scope);
    }
}
