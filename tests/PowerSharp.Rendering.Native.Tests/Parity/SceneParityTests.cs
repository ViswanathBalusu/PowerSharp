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
    private const int LargeDpi = 300;
    private static readonly string[] s_categories = ["fill", "stroke", "glyph", "image", "paint", "composite", "effects"];

    /// <summary>Gets the category and the name of each scene that is drawn at 300 DPI.</summary>
    public static IEnumerable<object[]> LargeScenes => s_categories.SelectMany(static category => ScenesOf(category, LargeDpi)).Select(static scene => new object[] { scene.Category, scene.Name });

    /// <summary>Gets or sets the test, which links the pictures of a difference.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("fill", 72)]
    [DataRow("fill", 96)]
    [DataRow("stroke", 72)]
    [DataRow("stroke", 96)]
    [DataRow("glyph", 72)]
    [DataRow("glyph", 96)]
    [DataRow("image", 72)]
    [DataRow("image", 96)]
    [DataRow("paint", 72)]
    [DataRow("paint", 96)]
    [DataRow("composite", 72)]
    [DataRow("composite", 96)]
    [DataRow("effects", 72)]
    [DataRow("effects", 96)]
    public void Scenes_DrawnByTheCore_MatchTheManagedRasterizer(string category, int dpi)
    {
        List<string> failures = [];
        foreach (ConformanceSceneInfo info in ScenesOf(category, dpi))
        {
            if (Compare(info, dpi) is { } failure)
            {
                failures.Add(failure);
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    // At 300 DPI each scene is a test, so that a few slow ones do not share one time limit.
    [TestMethod]
    [DynamicData(nameof(LargeScenes))]
    public void Scene_At300Dpi_MatchesTheManagedRasterizer(string category, string name)
    {
        ConformanceSceneInfo info = ScenesOf(category, LargeDpi).Single(scene => scene.Name == name);

        Assert.IsNull(Compare(info, LargeDpi));
    }

    // The managed rasterizer refuses a page above MaxRenderPixels.
    private static IEnumerable<ConformanceSceneInfo> ScenesOf(string category, int dpi)
    {
        double scale = dpi / 72.0;
        long most = new RasterLimits().MaxRenderPixels;
        return ConformanceScenes.All.Where(scene => scene.Category == category && scene.PageWidth * scale * scene.PageHeight * scale <= most);
    }

    private string? Compare(ConformanceSceneInfo info, int dpi)
    {
        ConformanceScene scene = ConformanceScenes.Load(info.Name);
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        using var native = new RasterParityBackend("native", scene, new RecordingFactory(api));
        (RgbaImage expected, RgbaImage actual) = native.RenderBoth(scene.List, dpi);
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
