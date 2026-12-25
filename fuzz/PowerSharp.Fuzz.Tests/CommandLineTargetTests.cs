// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the fuzz target of the command line of the <c>powersharp</c> tool (NFR-NFR-170, FR-LOW-141, FR-LOW-144).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-170")]
[Requirement("FR-LOW-141")]
public sealed class CommandLineTargetTests
{
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SeedsAndTheirPrefixes_PassTheOracle()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("command-line", out IFuzzTarget? target), "The target is not registered.");
        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            for (int length = 0; length <= seed.Length; length++)
            {
                FuzzExecution execution = Engine.RunInput(target, seed.Span[..length]);
                Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}: {Encoding.UTF8.GetString(seed.Span[..length])}");
            }
        }
    }

    [TestMethod]
    [DataRow("convert\ndeck.pptx\n-o\ndeck.pdf", "convert")]
    [DataRow("--help", "none")]
    [DataRow("convert\ndeck.pptx\n--password=S3cret", "refused")]
    [DataRow("walk", "refused")]
    public void TheOutcome_NamesTheCommand(string text, string expected)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        Assert.EndsWith("-" + expected, new CommandLineTarget().Run(Encoding.UTF8.GetBytes(text), scope).Outcome);
    }
}
