// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the target of the meshes of 3D models (T15.24.01, FR-MED-207): the seeds are drawn, and damaged models end with a reason.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-207")]
public sealed class GltfMeshTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("gltf-mesh", out IFuzzTarget? target), "The target 'gltf-mesh' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(input, scope);
    }

    [TestMethod]
    public void Seeds_AreDrawn()
    {
        Assert.HasCount(3, Target().Seeds);
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            FuzzRunResult result = Run(seed.Span);
            Assert.AreEqual(TextInput.Ok, result.Outcome);
            Assert.AreEqual(1, result.Elements);
        }
    }

    [TestMethod]
    public void DamagedInputs_PassTheOracle()
    {
        IFuzzTarget target = Target();
        byte[] seed = target.Seeds[0].ToArray();
        foreach (byte[] input in (byte[][])[[], new byte[1], new byte[4096], seed[..^1], seed[..(seed.Length / 2)], .. target.Seeds.Select(static item => item.ToArray())])
        {
            FuzzExecution execution = Engine.RunInput(target, input);
            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }

        Assert.AreNotEqual(TextInput.Ok, Run(seed.AsSpan(0, seed.Length / 2)).Outcome);
    }
}
