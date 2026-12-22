// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.EntryPoints;

/// <summary>Images of the pages of a selection (T24.20.03, FR-SCN-492).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RenderPagesTests
{
    private static readonly RasterOptions s_small = new() { Width = 32 };

    /// <summary>The background of slide n is n × 20 bright.</summary>
    [TestMethod]
    [Requirement("FR-SCN-492")]
    [DataRow(1, false, "20 40 80 100")]
    [DataRow(3, false, "20 40 80 100")]
    [DataRow(3, true, "20 40 60 80 100")]
    public void Pages_AreInOrderWithoutHiddenSlides(int degree, bool withHidden, string expected)
    {
        using TestSceneEnvironment scene = CreateDeck(5);
        scene.Presentation.Slides[2].Hidden = true;

        // The images belong to the caller: they are read after the enumeration.
        RenderedImage[] images = [.. scene.Presentation.RenderPages(
            PageSelection.AllSlides, s_small, new RenderOptions { MaxDegreeOfParallelism = degree, IncludeHiddenSlides = withHidden })];

        Assert.AreEqual(expected, string.Join(' ', images.Select(static image => image.Pixels.GetRowSpan(5)[20])));
        Assert.IsTrue(images.All(image => image.PresentationVersion == scene.Presentation.Version));
        foreach (RenderedImage image in images)
        {
            image.Dispose();
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-492")]
    public void NoPage_IsBuiltBeforeItIsAskedFor()
    {
        using TestSceneEnvironment scene = CreateDeck(3);
        var overlay = new Counter();

        using IEnumerator<RenderedImage> images = scene.Presentation.RenderPages(
            PageSelection.AllSlides, s_small, new RenderOptions { Overlay = overlay, MaxDegreeOfParallelism = 1 }).GetEnumerator();

        Assert.AreEqual(0, overlay.Pages);
        Assert.IsTrue(images.MoveNext());
        images.Current.Dispose();
        Assert.AreEqual(1, overlay.Pages);
    }

    private static TestSceneEnvironment CreateDeck(int slides)
    {
        var scene = new TestSceneEnvironment(slides);
        for (int i = 0; i < slides; i++)
        {
            byte gray = (byte)(20 * (i + 1));
            scene.Presentation.Slides[i].Background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(gray, gray, gray)));
        }

        return scene;
    }

    private sealed class Counter : ISceneOverlay
    {
        public int Pages { get; private set; }

        public void Render(PowerSharp.Graphics.Building.DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
        {
            Pages++;
        }
    }
}
