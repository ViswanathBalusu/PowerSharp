// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-327")]
public sealed class SaveAsImagesTests
{
    private static (List<PageRef> Pages, List<MemoryStream> Streams) Save(TestSceneEnvironment scene, RasterOptions? options = null, RenderOptions? render = null)
    {
        var pages = new List<PageRef>();
        var streams = new List<MemoryStream>();
        scene.Presentation.SaveAsImages(
            page =>
            {
                pages.Add(page);
                streams.Add(new MemoryStream());
                return streams[^1];
            },
            options,
            render);
        return (pages, streams);
    }

    /// <summary>A notes page is 540 × 720 points, which are 720 × 960 pixels at 96 dpi.</summary>
    [TestMethod]
    public void NotesPagesAndHandouts_AreSaved()
    {
        using var scene = new TestSceneEnvironment(slides: 3);

        (List<PageRef> notes, List<MemoryStream> streams) = Save(scene, render: new RenderOptions { PageLayout = new NotesPageLayout() });
        (List<PageRef> handouts, _) = Save(scene, render: new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.Two } });

        Assert.AreEqual("NotesPage0 NotesPage1 NotesPage2", string.Join(' ', notes.Select(static page => page.Kind.ToString() + page.Index)));
        Assert.AreEqual("HandoutPage0 HandoutPage1", string.Join(' ', handouts.Select(static page => page.Kind.ToString() + page.Index)));
        using var image = RasterImage.Decode(streams[0].ToArray());
        Assert.AreEqual((720, 960), (image.Width, image.Height));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void FiveSlides_ComeInOrder_AndTheStreamsStayOpen(int parallelism)
    {
        using var scene = new TestSceneEnvironment(slides: 5);
        for (int i = 0; i < 5; i++)
        {
            _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[i].Shapes.Shapes, "box", x: 50 * i);
        }

        (List<PageRef> pages, List<MemoryStream> streams) = Save(scene, render: new RenderOptions { MaxDegreeOfParallelism = parallelism });

        Assert.AreEqual("Slide0 Slide1 Slide2 Slide3 Slide4", string.Join(' ', pages.Select(static page => page.Kind.ToString() + page.Index)));
        Assert.AreEqual(5, streams.Select(static stream => Convert.ToHexString(stream.ToArray())).Distinct().Count(), "Every slide has its own picture.");
        foreach (MemoryStream stream in streams)
        {
            Assert.IsTrue(stream.CanWrite);
            using var image = RasterImage.Decode(stream.ToArray());
            Assert.AreEqual((1280, 720), (image.Width, image.Height));
        }
    }

    [TestMethod]
    public void TheFormat_IsHonoured()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        byte[] file = Save(scene, new RasterOptions { Format = RasterFormat.Jpeg, PixelFormat = RasterPixelFormat.Rgb24 }).Streams[0].ToArray();
        CollectionAssert.AreEqual(new byte[] { 0xFF, 0xD8, 0xFF }, file[..3]);
    }

    [TestMethod]
    [DataRow(false, "0 2")]
    [DataRow(true, "0 1 2")]
    public void HiddenSlides_NeedTheirOption(bool include, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        scene.Presentation.Slides[1].Hidden = true;
        (List<PageRef> pages, _) = Save(scene, render: new RenderOptions { IncludeHiddenSlides = include });
        Assert.AreEqual(expected, string.Join(' ', pages.Select(static page => page.Index)));
    }

    [TestMethod]
    public void Cancellation_StopsBetweenPages()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        using var source = new CancellationTokenSource();
        int calls = 0;
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => scene.Presentation.SaveAsImages(
            _ =>
            {
                calls++;
                source.Cancel();
                return new MemoryStream();
            },
            render: new RenderOptions { MaxDegreeOfParallelism = 1 },
            ct: source.Token));
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void WebP_IsWrittenForEverySlide()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        var files = new List<MemoryStream>();

        scene.Presentation.SaveAsImages(
            _ =>
            {
                files.Add(new MemoryStream());
                return files[^1];
            },
            new RasterOptions { Format = RasterFormat.WebP });

        Assert.HasCount(2, files);
        foreach (MemoryStream file in files)
        {
            CollectionAssert.AreEqual("RIFF"u8.ToArray(), file.ToArray()[..4]);
            CollectionAssert.AreEqual("WEBP"u8.ToArray(), file.ToArray()[8..12]);
        }

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => scene.Presentation.SaveAsImages(static _ => null!));
    }
}
