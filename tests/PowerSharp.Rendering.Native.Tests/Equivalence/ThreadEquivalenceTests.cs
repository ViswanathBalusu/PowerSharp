// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Equivalence;

/// <summary>Every number of threads draws the same bytes through the binding (T26.17.06, TR-NAT-011, RR-NAT-004).</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("TR-NAT-011")]
[Requirement("RR-NAT-004")]
public sealed class ThreadEquivalenceTests
{
    private static readonly int[] s_threads = [2, 3, 8];

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Scenes_AnyNumberOfThreads_AreTheSame()
    {
        List<string> failures = [];
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            Compare(info.Name, threads => EquivalencePages.Draw(info, threads, large: true), failures);
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void CorpusPages_AnyNumberOfThreads_AreTheSame()
    {
        _ = NativeBuild.ApiOrInconclusive();
        List<string> failures = [];
        foreach ((string name, DisplayList page) in EquivalencePages.CorpusOrInconclusive())
        {
            Compare(name, threads => EquivalencePages.Draw(name, page, RasterBackendOptions.Default, threads, large: true), failures);
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    private static void Compare(string name, Func<int, byte[]> draw, List<string> failures)
    {
        byte[] expected = draw(1);
        failures.AddRange(s_threads
            .Select(threads => (threads, Difference: EquivalencePages.Difference(expected, draw(threads))))
            .Where(static result => result.Difference is not null)
            .Select(result => $"{name}, {result.threads} threads: {result.Difference}"));
    }
}
