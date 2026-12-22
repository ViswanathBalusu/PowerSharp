// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.Tiff;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output.Tiff;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-325")]
[Requirement("FR-RAS-326")]
[Requirement("SR-RAS-005")]
public sealed class SaveAsTiffTests
{
    private static List<SortedDictionary<int, long[]>> Save(TestSceneEnvironment scene, TiffOptions? options = null, PageSelection? pages = null)
    {
        using var stream = new MemoryStream();
        scene.Presentation.SaveAsTiff(stream, options, pages);
        Assert.IsTrue(stream.CanWrite);
        return TiffTestReader.Pages(stream.ToArray());
    }

    private static RenderedImage Blank(float width, float height)
    {
        return new ManagedRasterBackend().Render(OutputPages.Page(width, height, new ColorF(1f, 1f, 1f, 1f)), new RasterOptions { Format = RasterFormat.Tiff, PixelFormat = RasterPixelFormat.Rgb24, Dpi = 72f });
    }

    [TestMethod]
    public void ThreeSlides_AreNumberedPages()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        List<SortedDictionary<int, long[]>> pages = Save(scene, new TiffOptions { Raster = new RasterOptions { Dpi = 48f } });

        Assert.HasCount(3, pages);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual((2L, (long)i, 3L), (pages[i][254][0], pages[i][297][0], pages[i][297][1]));
            Assert.AreEqual((640L, 360L, 48L), (pages[i][256][0], pages[i][257][0], pages[i][282][0]));
        }
    }

    [TestMethod]
    [Requirement("SR-RAS-006")]
    public void Titles_AreThePageNames_UnlessSwitchedOff()
    {
        using var scene = new TestSceneEnvironment();
        AutoShape title = scene.AddSlide().Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(0, 0, 100, 50), "Plan für 2027");
        title.Placeholder = new Placeholder(PlaceholderType.Title);
        _ = scene.AddSlide();

        List<SortedDictionary<int, long[]>> pages = Save(scene);
        Assert.AreEqual(("Plan für 2027", (string?)null), (TiffTestReader.Name(pages[0]), TiffTestReader.Name(pages[1])));
        Assert.IsNull(TiffTestReader.Name(Save(scene, new TiffOptions { WritePageNames = false })[0]));
    }

    [TestMethod]
    public void HiddenSlides_AreLeftOut_UnlessSelected()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        scene.Presentation.Slides[1].Hidden = true;
        Assert.HasCount(2, Save(scene));
        Assert.HasCount(3, Save(scene, pages: PageSelection.AllSlides with { IncludeHidden = true }));
        Assert.HasCount(3, Save(scene, new TiffOptions { Render = new RenderOptions { IncludeHiddenSlides = true } }));
        using var stream = new MemoryStream();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => scene.Presentation.SaveAsTiff(stream, pages: PageSelection.Slides()));
        Assert.AreEqual(0L, stream.Length);
    }

    [TestMethod]
    public void Pages_KeepTheirOwnSizes_AndNames()
    {
        (float Width, float Height)[] sizes = [(40f, 30f), (30f, 40f)];
        using var stream = new MemoryStream();
        MultiPageTiffExporter.Write(2, 2, i => new TiffSourcePage(Blank(sizes[i].Width, sizes[i].Height), i == 0 ? "First" : null), new RasterOptions(), stream, CancellationToken.None);
        List<SortedDictionary<int, long[]>> pages = TiffTestReader.Pages(stream.ToArray());
        Assert.AreEqual((40L, 30L, 30L, 40L), (pages[0][256][0], pages[0][257][0], pages[1][256][0], pages[1][257][0]));
        Assert.AreEqual(("First", (string?)null), (TiffTestReader.Name(pages[0]), TiffTestReader.Name(pages[1])));
    }

    [TestMethod]
    public void OnePage_IsNoPageOfADocument()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        SortedDictionary<int, long[]> page = Save(scene).Single();
        Assert.AreEqual((0L, 0L, 1L), (page[254][0], page[297][0], page[297][1]));
    }

    [TestMethod]
    public void AFailingPage_AbortsTheExport()
    {
        using var stream = new MemoryStream();
        InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => MultiPageTiffExporter.Write(
            3,
            1,
            i => i == 1 ? throw new InvalidDataException("page 1") : new TiffSourcePage(Blank(8f, 8f), null),
            new RasterOptions(),
            stream,
            CancellationToken.None));
        Assert.AreEqual("page 1", thrown.Message);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void NoMorePagesLive_ThanAreInFlight(int degree)
    {
        var images = new List<RenderedImage>();
        int peak = 0;
        using var stream = new MemoryStream();
        MultiPageTiffExporter.Write(
            10,
            degree,
            _ =>
            {
                RenderedImage image = Blank(8f, 8f);
                lock (images)
                {
                    images.Add(image);
                    peak = Math.Max(peak, images.Count(static held => !held.Pixels.IsDisposed));
                }

                return new TiffSourcePage(image, null);
            },
            new RasterOptions(),
            stream,
            CancellationToken.None);
        Assert.IsLessThanOrEqualTo(degree, peak);
        Assert.IsTrue(images.All(static image => image.Pixels.IsDisposed));
        Assert.HasCount(10, TiffTestReader.Pages(stream.ToArray()));
    }
}
