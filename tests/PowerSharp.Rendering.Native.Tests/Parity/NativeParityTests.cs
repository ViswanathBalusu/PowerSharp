// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Testing.Parity;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Raster.Parity;
using PowerSharp.Testing;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>
/// The managed rasterizer and the native core on the conformance scenes, at 1x and 2x (T36.07.01, T36.07.04; FR-TST-261, FR-TST-262, FR-TST-263, RR-TST-004). The workflow
/// <c>native</c> runs the class on every RID with a native build. Failures leave pictures and <c>parity-&lt;rid&gt;-*.sarif</c> in the folder that <c>POWERSHARP_PARITY_OUTPUT</c> names.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("FR-TST-261")]
[Requirement("FR-TST-262")]
[Requirement("FR-TST-263")]
[Requirement("RR-TST-004")]
public sealed class NativeParityTests
{
    private const string OutputVariable = "POWERSHARP_PARITY_OUTPUT";

    // The factory of the native engine. T26.04.05 adds NativeRasterBackend, the managed side of render_page; return its factory here, and the tests below run.
    private static IRasterBackendFactory? NativeFactory => null;

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(1)]
    [DataRow(2)]
    public void ConformanceScenes_AgreeWithTheManagedRasterizer(int scale)
    {
        IRasterBackendFactory factory = Require();
        string? output = Environment.GetEnvironmentVariable(OutputVariable);
        List<ParityResult> results = [];
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            ConformanceScene scene = ConformanceScenes.Load(info.Name);
            using var managed = new RasterParityBackend("managed", scene);
            using var native = new RasterParityBackend("native " + RuntimeInformation.RuntimeIdentifier, scene, factory);
            results.Add(ParityHarness.Compare(info.Name, scene.List, scale, managed, native, string.IsNullOrEmpty(output) ? null : output));
        }

        Report(results, $"pages-{scale}x", output);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Islands_AgreeWithTheManagedRasterizer()
    {
        IRasterBackendFactory factory = Require();
        List<ParityResult> results = [];
        foreach (ConformanceSceneInfo info in ConformanceScenes.All.Where(static scene => scene.Category is "effects" or "composite" or "image"))
        {
            ConformanceScene scene = ConformanceScenes.Load(info.Name);
            var request = IslandRequest.ForPage(scene.List, new RectangleF(0, 0, info.PageWidth, info.PageHeight), 150);
            using var managed = new RasterParityBackend("managed", scene);
            using var native = new RasterParityBackend("native", scene, factory);
            results.Add(ParityHarness.CompareImages(info.Name, 1, managed.Render(request), native.Render(request)));
        }

        Report(results, "islands", Environment.GetEnvironmentVariable(OutputVariable));
    }

    private static IRasterBackendFactory Require()
    {
        if (NativeFactory is not { } factory)
        {
            Assert.Inconclusive("The native core has no managed raster engine yet (T26.04.05).");
            throw new InvalidOperationException();
        }

        if (!factory.IsAvailable)
        {
            Assert.Inconclusive("The native core is not available: " + factory.UnavailableReason);
        }

        return factory;
    }

    private static void Report(List<ParityResult> results, string run, string? output)
    {
        string rid = RuntimeInformation.RuntimeIdentifier;
        if (!string.IsNullOrEmpty(output))
        {
            SarifRunBuilder builder = HarnessRules.Create(HarnessRules.ParityHarness)
                .WithInvocation(new HarnessInvocation("tests/scenes", new Dictionary<string, string> { ["runtime"] = RuntimeInformation.FrameworkDescription }));
            foreach (HarnessFinding finding in results.Select(result => result.ToFinding(rid)).OfType<HarnessFinding>())
            {
                _ = builder.AddFinding(finding);
            }

            Directory.CreateDirectory(output);
            SarifLog.Create(builder.Build()).WriteTo(Path.Combine(output, $"parity-{rid}-{run}.sarif"));
        }

        ParityResult[] failed = [.. results.Where(static result => !result.Passed)];
        Assert.IsEmpty(failed, $"{failed.Length} of {results.Count} differ on {rid}:{Environment.NewLine}{string.Join(Environment.NewLine, failed.Select(static result => result.ToString()))}");
    }
}
