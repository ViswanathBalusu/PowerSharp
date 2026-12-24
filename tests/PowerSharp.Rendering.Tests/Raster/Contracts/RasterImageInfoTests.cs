// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Contracts;

/// <summary>The metadata of rendered images for the results of tools (T25.18.05). That it fits the published schema is a case of RasterSchemaTests of the schema generator.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-403")]
public sealed class RasterImageInfoTests
{
    [TestMethod]
    public void ManagedRender_ReportsWhatItDrew()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        slide.Shapes.Shapes.Clear();
        RasterOptions options = new() { Width = 640, Format = RasterFormat.Tiff, PixelFormat = RasterPixelFormat.Rgb24, Backend = RasterBackendKind.Managed };

        RasterImageInfo info;
        using (RenderedImage image = slide.RenderToImage(options))
        {
            info = image.Info;
            Assert.AreEqual((image.Width, image.Height, image.Dpi, image.PresentationVersion), (info.Width, info.Height, info.Dpi, info.PresentationVersion));
        }

        Assert.AreEqual(640, info.Width);
        Assert.AreEqual((RasterFormat.Tiff, RasterPixelFormat.Rgb24, RasterBackendKind.Managed), (info.Format, info.PixelFormat, info.Backend));
    }

    [TestMethod]
    public void Json_HasEveryMemberInTheSpellingOfTheOptions()
    {
        var info = new RasterImageInfo(1280, 720, 96, RasterFormat.Png, RasterPixelFormat.Rgba32, RasterBackendKind.Managed, 0);

        Assert.AreEqual("""{"width":1280,"height":720,"dpi":96,"format":"png","pixelFormat":"rgba32","backend":"managed","presentationVersion":0}""", info.ToJson());
        Assert.AreEqual(info, RasterImageInfo.FromJson(info.ToJson()));
        _ = Assert.ThrowsExactly<JsonException>(static () => RasterImageInfo.FromJson("""{"width":1280}"""));
    }
}
