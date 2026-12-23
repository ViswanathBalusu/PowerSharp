// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Testing.Parity;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Parity;

/// <summary>
/// The comparison of raster islands and of image resampling (T36.07.03; FR-TST-263). The second backend is a managed engine here; NativeParityTests runs the same comparisons with
/// the native core.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("FR-TST-263")]
public sealed class IslandParityTests
{
    /// <summary>The scenes with effects, blend modes and soft masks, which exporters turn into islands, and those with images.</summary>
    public static IEnumerable<string> Scenes()
    {
        return ConformanceScenes.All.Where(static scene => scene.Category is "effects" or "composite" or "image").Select(static scene => scene.Name);
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Island_IsTheSameInBothBackends(string name)
    {
        ParityResult result = CompareIsland(name, new ChangedEngine());

        Assert.IsTrue(result.Passed, result.ToString());
    }

    [TestMethod]
    public void IslandWithAnotherFillRule_Fails()
    {
        Assert.IsFalse(CompareIsland("fill-star-nonzero", new ChangedEngine { Page = ChangedEngine.SwapFillRules }).Passed);
    }

    // The scene draws the same small image enlarged with each mode. A backend that uses one mode for all of them is wrong for the other three.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(ModesAndScales))]
    public void ResamplingWithOneModeForAll_Fails(ImageInterpolation mode, int scale)
    {
        ConformanceScene scene = InterpolationScene();
        using var reference = new RasterParityBackend("managed", scene);
        using var changed = new RasterParityBackend("changed", scene, new ChangedEngine { Parameters = parameters => parameters with { InterpolationOverride = mode } });

        ParityResult result = ParityHarness.Compare(scene.Info.Name, scene.List, scale, reference, changed);

        Assert.IsFalse(result.Passed, result.ToString());
        Assert.Contains("DrawImage", result.Command!.Text);
    }

    [TestMethod]
    public void ResamplingWithTheModeOfEachImage_Passes()
    {
        ConformanceScene scene = InterpolationScene();
        using var reference = new RasterParityBackend("managed", scene);
        using var same = new RasterParityBackend("same", scene, new ChangedEngine());

        foreach (int scale in ParityScales.All)
        {
            Assert.IsTrue(ParityHarness.Compare(scene.Info.Name, scene.List, scale, reference, same).Passed);
        }
    }

    private static IEnumerable<(ImageInterpolation Mode, int Scale)> ModesAndScales()
    {
        return from mode in (ImageInterpolation[])[ImageInterpolation.Nearest, ImageInterpolation.Bilinear, ImageInterpolation.Bicubic, ImageInterpolation.HighQuality]
               from scale in ParityScales.All
               select (mode, scale);
    }

    private static ConformanceScene InterpolationScene()
    {
        return ConformanceScenes.Load("image-interpolation-quadruple");
    }

    private static ParityResult CompareIsland(string name, ChangedEngine engine)
    {
        ConformanceScene scene = ConformanceScenes.Load(name);
        var request = IslandRequest.ForPage(scene.List, new RectangleF(0, 0, scene.List.PageSize.Width, scene.List.PageSize.Height), 150);
        using var reference = new RasterParityBackend("managed", scene);
        using var candidate = new RasterParityBackend("changed", scene, engine);
        return ParityHarness.CompareImages(name, 1, reference.Render(request), candidate.Render(request));
    }
}
