// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>The pixel budgets of images for vision models (T38.05.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class VisionBudgetTests
{
    // 1.15 megapixels limit the first two: the square root of 1,150,000 / (960 · 540) is 1.4894. The long edge limits the third: 1,568 / 1,600.
    [TestMethod]
    [Requirement("FR-AIX-170")]
    [DataRow(960f, 540f, 1429, 804)]
    [DataRow(540f, 960f, 804, 1429)]
    [DataRow(1600f, 200f, 1568, 196)]
    public void TheDefaultBudget_GivesTheLargestSize(float width, float height, int expectedWidth, int expectedHeight)
    {
        Assert.AreEqual((expectedWidth, expectedHeight), VisionProfiles.Standard.Fit(new SizeF(width, height)));
    }

    [TestMethod]
    [Requirement("FR-AIX-170")]
    public void EverySize_KeepsToBothLimits()
    {
        foreach (float width in new[] { 0.01f, 1f, 72f, 720f, 959.9f, 4032f })
        {
            foreach (float height in new[] { 0.01f, 1f, 72f, 720f, 959.9f, 4032f })
            {
                foreach ((int edge, long pixels) in new[] { (1, 1L), (1568, 1_150_000L), (1568, 1000L), (16, 1_000_000L) })
                {
                    (int w, int h) = new VisionBudget(edge, pixels).Fit(new SizeF(width, height));
                    Assert.IsTrue(w >= 1 && h >= 1 && w <= edge && h <= edge && (long)w * h <= pixels, $"{width}x{height} in {edge}, {pixels}: {w}x{h}");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-AIX-176")]
    public void AProfile_IsChosenByName()
    {
        Assert.AreEqual(new VisionBudget(1568, 1_150_000), VisionProfiles.Get("standard"));
        Assert.AreEqual(new VisionRenderOptions(), VisionRenderOptions.ForProfile("standard"));
        Assert.Contains("standard", Assert.Throws<ArgumentException>(static () => VisionProfiles.Get("Standard")).Message);
    }

    [TestMethod]
    [Requirement("FR-AIX-170")]
    public void InvalidOptions_AreRefused()
    {
        using var scene = new Scene.Testing.TestSceneEnvironment(slides: 1);
        VisionRenderOptions[] invalid =
        [
            new() { MaxLongEdge = 0 },
            new() { MaxPixels = 0 },
            new() { MaxLongEdge = 1_000_000 },
            new() { Format = (VisionImageFormat)9 },
            new() { JpegQuality = 0 },
            new() { MarkScope = (MarkScope)9 },
            new() { CropPaddingPx = -1 },
        ];
        foreach (VisionRenderOptions options in invalid)
        {
            _ = Assert.Throws<ArgumentException>(() => scene.Render(options), options.ToString());
        }
    }
}
