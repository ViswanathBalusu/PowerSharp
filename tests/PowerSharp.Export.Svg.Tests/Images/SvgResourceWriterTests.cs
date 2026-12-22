// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg.Images;
using PowerSharp.Graphics.Images;
using PowerSharp.Testing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg.Tests.Images;

[TestClass]
public sealed class SvgResourceWriterTests
{
    [TestMethod]
    [Requirement("FR-SVG-052")]
    public void AnExternalImage_IsAFileNamedByItsContent()
    {
        var output = new MemoryExportOutput();
        var scene = new SvgPictureScene { Resources = new SvgResourceWriter(output) };
        ImageResource image = scene.Png(4, 2);
        scene.Draw(image, 0f, 0f, 20f, 10f);

        string svg = scene.Emit();

        string path = "images/" + BlobId.Compute(scene.File(image)).ToString()[..12] + ".png";
        Assert.Contains("xlink:href=\"" + path + "\"", svg);
        CollectionAssert.AreEqual(scene.File(image), output.Files[path].ToArray());
        Assert.AreEqual((0, 1), (scene.Images!.EmbeddedCount, scene.Images.ExternalCount));
    }

    [TestMethod]
    [Requirement("FR-SVG-052")]
    public void TheCallback_ChoosesTheUrl_NotThePath()
    {
        var output = new MemoryExportOutput();
        SvgResource? seen = null;
        var writer = new SvgResourceWriter(output, resource =>
        {
            seen = resource;
            return "https://cdn.example/a?b=1&c=2";
        });
        var scene = new SvgPictureScene { Resources = writer };
        scene.Draw(scene.Png(4, 2), 0f, 0f, 20f, 10f);

        Assert.Contains("xlink:href=\"https://cdn.example/a?b=1&amp;c=2\"", scene.Emit());
        Assert.AreEqual(SvgResourceKind.Image, seen!.Kind);
        Assert.AreEqual("image/png", seen.MediaType);
        Assert.AreEqual(seen.SuggestedPath, output.Files.Keys.Single());
    }

    [TestMethod]
    [Requirement("FR-SVG-052")]
    public void ThePagesOfADeck_ShareTheFile_WhenItHasEnoughPixels()
    {
        var output = new MemoryExportOutput();
        var writer = new SvgResourceWriter(output, shared: true);
        var shared = new SvgSharedImages();
        foreach (float size in new[] { 20f, 10f, 40f })
        {
            var scene = new SvgPictureScene { Resources = writer, Shared = shared, Resolution = 72f };
            scene.Draw(scene.Png(80, 80), 0f, 0f, size, size);
            _ = scene.Emit();
            Assert.AreEqual(1, scene.Images!.ExternalCount);
        }

        // 20 points, the smaller 10 points from the same file, and 40 points, which need more pixels.
        Assert.HasCount(2, output.Files);
    }

    [TestMethod]
    [Requirement("FR-SVG-052")]
    public void APathThatLeavesTheFolder_IsRefused()
    {
        var writer = new SvgResourceWriter(new MemoryExportOutput());
        foreach (string path in new[] { "../a.png", "/a.png", "C:/a.png", "images/../../a.png" })
        {
            _ = Assert.Throws<ArgumentException>(() => writer.Write(SvgResourceKind.Image, path, "image/png", [1]), path);
        }
    }
}
