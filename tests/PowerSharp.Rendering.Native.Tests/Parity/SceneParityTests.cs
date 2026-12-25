// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Raster.Parity;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>
/// The conformance scenes that the native core draws itself, compared with the managed rasterizer at three resolutions (T26.05.07, T26.06.05, T26.07.06, T26.07.07, T26.08.03,
/// T26.09.07, T26.19.04; RR-NAT-002, RR-NAT-003). A page that falls back to the managed rasterizer fails, because its comparison would say nothing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("RR-NAT-002")]
[Requirement("RR-NAT-003")]
public sealed class SceneParityTests
{
    /// <summary>Gets or sets the test, which links the pictures of a difference.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("fill", 72, 0)]
    [DataRow("fill", 96, 0)]
    [DataRow("fill", 300, 0)]
    [DataRow("fill", 300, 1)]
    [DataRow("fill", 300, 2)]
    [DataRow("fill", 300, 3)]
    [DataRow("fill", 300, 4)]
    [DataRow("fill", 300, 5)]
    [DataRow("fill", 300, 6)]
    [DataRow("fill", 300, 7)]
    [DataRow("stroke", 72, 0)]
    [DataRow("stroke", 96, 0)]
    [DataRow("stroke", 300, 0)]
    [DataRow("stroke", 300, 1)]
    [DataRow("stroke", 300, 2)]
    [DataRow("stroke", 300, 3)]
    [DataRow("stroke", 300, 4)]
    [DataRow("stroke", 300, 5)]
    [DataRow("stroke", 300, 6)]
    [DataRow("stroke", 300, 7)]
    [DataRow("glyph", 72, 0)]
    [DataRow("glyph", 96, 0)]
    [DataRow("glyph", 300, 0)]
    [DataRow("glyph", 300, 1)]
    [DataRow("glyph", 300, 2)]
    [DataRow("glyph", 300, 3)]
    [DataRow("glyph", 300, 4)]
    [DataRow("glyph", 300, 5)]
    [DataRow("glyph", 300, 6)]
    [DataRow("glyph", 300, 7)]
    [DataRow("image", 72, 0)]
    [DataRow("image", 96, 0)]
    [DataRow("image", 300, 0)]
    [DataRow("image", 300, 1)]
    [DataRow("image", 300, 2)]
    [DataRow("image", 300, 3)]
    [DataRow("image", 300, 4)]
    [DataRow("image", 300, 5)]
    [DataRow("image", 300, 6)]
    [DataRow("image", 300, 7)]
    [DataRow("paint", 72, 0)]
    [DataRow("paint", 96, 0)]
    [DataRow("paint", 300, 0)]
    [DataRow("paint", 300, 1)]
    [DataRow("paint", 300, 2)]
    [DataRow("paint", 300, 3)]
    [DataRow("paint", 300, 4)]
    [DataRow("paint", 300, 5)]
    [DataRow("paint", 300, 6)]
    [DataRow("paint", 300, 7)]
    [DataRow("composite", 72, 0)]
    [DataRow("composite", 96, 0)]
    [DataRow("composite", 300, 0)]
    [DataRow("composite", 300, 1)]
    [DataRow("composite", 300, 2)]
    [DataRow("composite", 300, 3)]
    [DataRow("composite", 300, 4)]
    [DataRow("composite", 300, 5)]
    [DataRow("composite", 300, 6)]
    [DataRow("composite", 300, 7)]
    [DataRow("effects", 72, 0)]
    [DataRow("effects", 96, 0)]
    [DataRow("effects", 300, 0)]
    [DataRow("effects", 300, 1)]
    [DataRow("effects", 300, 2)]
    [DataRow("effects", 300, 3)]
    [DataRow("effects", 300, 4)]
    [DataRow("effects", 300, 5)]
    [DataRow("effects", 300, 6)]
    [DataRow("effects", 300, 7)]
    public void Scenes_DrawnByTheCore_MatchTheManagedRasterizer(string category, int dpi, int part)
    {
        // Every eighth scene in a test at 300 DPI, so that each is far from its time limit on a slow machine too.
        int parts = dpi == 300 ? 8 : 1;
        List<string> failures = [];
        foreach (ConformanceSceneInfo info in ConformanceScenes.All.Where(scene => scene.Category == category).Where((_, index) => index % parts == part))
        {
            // The managed rasterizer refuses a page above MaxRenderPixels.
            double scale = dpi / 72.0;
            if (info.PageWidth * scale * info.PageHeight * scale > new RasterLimits().MaxRenderPixels)
            {
                continue;
            }

            if (Compare(info, dpi) is { } failure)
            {
                failures.Add(failure);
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    private string? Compare(ConformanceSceneInfo info, int dpi)
    {
        ConformanceScene scene = ConformanceScenes.Load(info.Name);
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        using var managed = new RasterParityBackend("managed", scene);
        using var native = new RasterParityBackend("native", scene, new RecordingFactory(api));
        RgbaImage expected = managed.Render(scene.List, dpi);
        RgbaImage actual = native.Render(scene.List, dpi);
        foreach ((PsStatus status, string? error) in api.Renders)
        {
            if (status != PsStatus.Ok)
            {
                return $"{info.Name}: not drawn by the core: {status}, {error}";
            }
        }

        return api.Renders.Count == 0
            ? $"{info.Name}: the core was not asked"
            : ParityAssert.Compare(TestContext, $"{info.Name}-{dpi}", expected, actual, info.Tolerance);
    }
}
