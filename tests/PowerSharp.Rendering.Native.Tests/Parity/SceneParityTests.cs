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
/// The conformance scenes that the native core draws itself, compared with the managed rasterizer at three resolutions (T26.05.07, T26.06.05, T26.07.06, T26.07.07, T26.08.03;
/// RR-NAT-002, RR-NAT-003). A page that falls back to the managed rasterizer fails, because its comparison would say nothing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("RR-NAT-002")]
[Requirement("RR-NAT-003")]
public sealed class SceneParityTests
{
    // Scenes of the enabled categories with something that a later story draws.
    private static readonly Dictionary<string, string> s_later = new()
    {
        ["paint-sweep-extend-modes"] = "S26.19, sweep gradients",
        ["paint-sweep-full-range"] = "S26.19, sweep gradients",
        ["paint-sweep-partial-range"] = "S26.19, sweep gradients",
        ["paint-sweep-equal-angles"] = "S26.19, sweep gradients",
        ["paint-sweep-transform"] = "S26.19, sweep gradients",
        ["paint-sweep-center-position"] = "S26.19, sweep gradients",
        ["glyph-gradient-fill"] = "S26.19, sweep gradients",
        ["composite-clip-glyphs-gradient"] = "S26.19, sweep gradients",
        ["composite-clip-nested"] = "S26.09, layers",
        ["image-vector"] = "S26.09, the layer of a translucent vector image",
    };

    /// <summary>Gets or sets the test, which links the pictures of a difference.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("fill", 72)]
    [DataRow("fill", 96)]
    [DataRow("fill", 300)]
    [DataRow("stroke", 72)]
    [DataRow("stroke", 96)]
    [DataRow("stroke", 300)]
    [DataRow("glyph", 72)]
    [DataRow("glyph", 96)]
    [DataRow("glyph", 300)]
    [DataRow("image", 72)]
    [DataRow("image", 96)]
    [DataRow("image", 300)]
    [DataRow("paint", 72)]
    [DataRow("paint", 96)]
    [DataRow("paint", 300)]
    [DataRow("composite", 72)]
    [DataRow("composite", 96)]
    [DataRow("composite", 300)]
    public void Scenes_DrawnByTheCore_MatchTheManagedRasterizer(string category, int dpi)
    {
        List<string> failures = [];
        foreach (ConformanceSceneInfo info in ConformanceScenes.All.Where(scene => IsEnabled(scene, category) && !s_later.ContainsKey(scene.Name)))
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

    /// <summary>A scene leaves the list of the ones to come when the core draws it.</summary>
    [TestMethod]
    public void Scenes_OfLaterStories_AreHandedBackBeforeAnyPixel()
    {
        List<string> drawn = [];
        foreach ((string name, string story) in s_later)
        {
            ConformanceScene scene = ConformanceScenes.Load(name);
            var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
            using var native = new RasterParityBackend("native", scene, new RecordingFactory(api));
            _ = native.Render(scene.List, 72);
            if (api.Renders is not [(PsStatus.Unsupported, _)])
            {
                drawn.Add($"{name} ({story}): {string.Join(", ", api.Renders)}");
            }
        }

        Assert.IsEmpty(drawn, string.Join(Environment.NewLine, drawn));
    }

    // Of the composite category the scenes of clips; its layers follow with S26.09.
    private static bool IsEnabled(ConformanceSceneInfo info, string category)
    {
        return info.Category == category && (category != "composite" || info.Name.StartsWith("composite-clip-", StringComparison.Ordinal));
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

    private sealed class RecordingFactory(INativeRenderApi api) : IRasterBackendFactory
    {
        public RasterBackendKind Kind => RasterBackendKind.Native;

        public bool IsAvailable => true;

        public bool IsEnabledForCurrentPlatform => true;

        public string? UnavailableReason => null;

        public IRasterEngine CreateEngine(RasterBackendOptions options)
        {
            return new NativeRasterBackend(new NativeRasterResources(api), options, new NativeBackendOptions(NativeMode.Prefer));
        }
    }
}
