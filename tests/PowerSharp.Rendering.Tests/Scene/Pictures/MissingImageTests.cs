// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>Missing and linked pictures (T24.05.05, FR-SCN-215, FR-SCN-217, FR-IMG-073).</summary>
[TestClass]
public sealed class MissingImageTests
{
    private const string Placeholder = "FillPath StrokePath FillPath";

    private static readonly Uri s_link = new("https://example.invalid/picture.png");

    [TestMethod]
    public void CorruptPicture_DrawsThePlaceholder()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        byte[] corrupt = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(scene.Presentation.Images.Add(corrupt).Reference)));

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(Placeholder, PictureScene.Order(page));
        scene.Sink.AssertCount("PS1406", 1);
    }

    [TestMethod]
    public void SharedLinkWithoutResolver_IsReportedOnce()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(link: s_link)));
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(link: s_link)), y: 200);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(Placeholder + " " + Placeholder, PictureScene.Order(page));
        scene.Sink.AssertCodes("PS1405");
    }

    [TestMethod]
    public void Resolver_DeliversTheBytes()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureScene.AddImage(scene).TryResolve(scene.Presentation, out PresentationImage? image);
        using var bytes = new MemoryStream();
        using (Stream content = image!.OpenRead())
        {
            content.CopyTo(bytes);
        }

        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(link: s_link), mode: new StretchMode(null)));
        var resolver = new Resolver(bytes.ToArray());

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Resources = resolver });

        Assert.HasCount(1, page.Commands(Opcode.DrawImage).ToArray());
        Assert.AreEqual(1, resolver.Calls);
        scene.Sink.AssertNone();
    }

    private sealed class Resolver(byte[] bytes) : IResourceResolver
    {
        public int Calls { get; private set; }

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return ValueTask.FromResult((ResourceResolution)new ResourceResolution.Provided(ResourceContent.FromBytes(bytes, "image/png")));
        }
    }
}
