// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Options;

/// <summary>The image options of a session and the only path of linked pictures (FR-SCN-364, FR-SCN-365, FR-SCN-513, T24.12.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImageOptionsTests
{
    [TestMethod]
    [Requirement("FR-SCN-364")]
    [DataRow(false, 8, 4)]
    [DataRow(true, 4, 8)]
    public void ApplyImageOrientation_ReachesTheImageAndTheMaterializer(bool apply, int width, int height)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ImageReference turned = scene.Presentation.Images.Add(TurnedJpeg()).Reference;
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(turned), mode: new StretchMode(null)));
        using RenderSession session = scene.NewSession(new RenderOptions { ApplyImageOrientation = apply });

        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
        var image = (ImageResource)page.DisplayList.Resources.Images.AsSpan().ToArray()[0];
        using MaterializedImage pixels = session.ImageMaterializer.Materialize(image, new Size2I(64, 64));

        Assert.AreEqual(new Size2I(width, height), image.PixelSize);
        Assert.AreEqual((width, height), (pixels.Size.Width, pixels.Size.Height), $"{pixels.Size} {image.Crop}");
    }

    [TestMethod]
    [Requirement("FR-SCN-365")]
    [Requirement("FR-SCN-513")]
    public void Resolver_SeesEveryLinkedPicture_AndNothingElseIsRead()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Uri[] links = [new("https://example.invalid/a.png"), new("file:///nowhere/b.png")];
        for (int i = 0; i < links.Length; i++)
        {
            _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(link: links[i]), mode: new StretchMode(null)), x: i * 220);
        }

        var resolver = new RecordingResolver();

        _ = scene.BuildSlide(0, new RenderOptions { Resources = resolver });

        CollectionAssert.AreEquivalent(links.Select(static link => link.OriginalString).ToArray(), resolver.Seen);
        scene.Sink.AssertCodes("PS1405", "PS1405");
    }

    [TestMethod]
    [Requirement("FR-SCN-365")]
    public void WithoutResolver_EachLinkIsReportedAndDrawsAPlaceholder()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(link: new Uri("https://example.invalid/a.png")), mode: new StretchMode(null)));

        ScenePage page = scene.BuildSlide(0);

        Assert.IsEmpty(page.Commands(Opcode.DrawImage));
        scene.Sink.AssertCodes("PS1405");
    }

    // A JPEG of 8 by 4 pixels with an Exif block that says orientation 6: turn a quarter to show it.
    private static byte[] TurnedJpeg()
    {
        using var image = RasterImage.Create(8, 4, PowerSharp.Imaging.PixelFormat.Rgba32);
        using var output = new MemoryStream();
        image.Encode(output, new JpegEncoderOptions());
        byte[] jpeg = output.ToArray();
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22, .. "Exif\0\0"u8, .. "MM\0*"u8, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0,
        ];
        BinaryPrimitives.WriteUInt16BigEndian(exif.AsSpan(2), (ushort)(exif.Length - 2));
        return [.. jpeg.AsSpan(0, 2), .. exif, .. jpeg.AsSpan(2)];
    }

    private sealed class RecordingResolver : IResourceResolver
    {
        public List<string> Seen { get; } = [];

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Seen.Add(request.Target);
            return ValueTask.FromResult((ResourceResolution)new ResourceResolution.Provided(ResourceContent.FromBytes(new byte[] { 1, 2, 3 }, "image/png")));
        }
    }
}
