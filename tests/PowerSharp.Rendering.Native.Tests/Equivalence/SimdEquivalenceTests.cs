// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Native.Tests.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Equivalence;

/// <summary>Every SIMD path that the processor has draws the bytes of the scalar one through the binding (T26.17.06, TR-NAT-010, FR-NAT-151).</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[DoNotParallelize] // The switch and the variable that force a path hold for the process.
[Requirement("TR-NAT-010")]
[Requirement("FR-NAT-151")]
public sealed class SimdEquivalenceTests
{
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Scenes_AnyPath_AreTheSame()
    {
        string[] levels = LevelsOrInconclusive();
        List<string> failures = [];
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            Compare(info.Name, levels, () => EquivalencePages.Draw(info, 1), failures);
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void CorpusPages_AnyPath_AreTheSame()
    {
        string[] levels = LevelsOrInconclusive();
        List<string> failures = [];
        foreach ((string name, DisplayList page) in EquivalencePages.CorpusOrInconclusive())
        {
            Compare(name, levels, () => EquivalencePages.Draw(name, page, RasterBackendOptions.Default, 1), failures);
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    // The path that the core chooses by itself is one of them.
    private static string[] LevelsOrInconclusive()
    {
        _ = NativeBuild.ApiOrInconclusive();
        string[] levels = [.. SimdScope.Available(NativeRenderCore.Status.CpuFeatures).Skip(1)];
        if (levels.Length == 0)
        {
            Assert.Inconclusive("The library has only scalar kernels for this processor.");
        }

        return levels;
    }

    private static void Compare(string name, string[] levels, Func<byte[]> draw, List<string> failures)
    {
        byte[] Forced(string level)
        {
            using var scope = new SimdScope(level);
            return draw();
        }

        byte[] expected = Forced("scalar");
        failures.AddRange(levels
            .Select(level => (level, Difference: EquivalencePages.Difference(expected, Forced(level))))
            .Where(static result => result.Difference is not null)
            .Select(result => $"{name}, {result.level}: {result.Difference}"));
    }
}
