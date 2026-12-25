// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Tests.Scene.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Models;

/// <summary>Posters of 3D models at a save and in pictures of slides (T15.24.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-207")]
public sealed class Model3DPosterRendererTests
{
    private const string Texture = ",\"baseColorTexture\":{\"index\":0}";

    private static void Turn(Model3DFrame frame)
    {
        frame.View = frame.View with { ModelRotation = new Rotation3D(default, Angle.FromDegrees(30), default) };
    }

    private static PictureFill Picture(Presentation presentation)
    {
        byte[] png = Model3DPosterRenderer.Instance.RenderPoster(MeshRasterizerTests.Add(presentation, GlbBuilder.Cube(color: "1,0,0")), CancellationToken.None)!.Value.ToArray();
        return new PictureFill(new Blip(presentation.Images.Add(png).Reference), null, new StretchMode(null));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ASave_DrawsPostersThatAreOutOfDate(bool isAsync)
    {
        using var presentation = Presentation.Create();
        Model3DFrame added = MeshRasterizerTests.Add(presentation, GlbBuilder.Cube());
        Model3DFrame turned = MeshRasterizerTests.Add(presentation, GlbBuilder.Cube());
        Model3DFrame kept = MeshRasterizerTests.Add(presentation, GlbBuilder.Cube());
        turned.Poster = kept.Poster = Picture(presentation);
        Turn(turned);
        PictureFill placeholder = added.Poster!;
        PictureFill own = kept.Poster!;
        Assert.IsTrue(turned.IsPosterStale);

        await SaveAsync(presentation, isAsync);
        Assert.AreEqual(placeholder, added.Poster, "Without a renderer nothing changes.");
        Assert.IsTrue(turned.IsPosterStale);

        presentation.Model3DPosterRenderer = Model3DPosterRenderer.Instance;
        using Presentation loaded = await SaveAsync(presentation, isAsync);

        Assert.AreNotEqual(placeholder, added.Poster);
        Assert.IsFalse(turned.IsPosterStale);
        Assert.AreNotEqual(added.Poster, turned.Poster);
        Assert.AreEqual(own, kept.Poster);
        Assert.AreEqual(turned.Poster!.Blip.Image, loaded.Slides[0].Shapes.Shapes.OfType<Model3DFrame>().First(frame => frame.Name == turned.Name).Poster!.Blip.Image);

        // A second save draws nothing.
        PictureFill drawn = turned.Poster;
        _ = await SaveAsync(presentation, isAsync);
        Assert.AreSame(drawn, turned.Poster);
    }

    [TestMethod]
    public void AModelThatCannotBeDrawn_KeepsItsPoster()
    {
        using var presentation = Presentation.Create();
        presentation.Model3DPosterRenderer = Model3DPosterRenderer.Instance;
        foreach (byte[] model in new[] { ObjectFrameRendererTests.Glb(), GlbBuilder.Cube(texture: Texture) })
        {
            Model3DFrame frame = MeshRasterizerTests.Add(presentation, model);
            PictureFill? poster = frame.Poster;
            Turn(frame);
            presentation.Save(Stream.Null, DocumentFormat.Pptx);
            Assert.AreEqual(poster, frame.Poster);
            Assert.IsTrue(frame.IsPosterStale);
        }
    }

    // A picture of a slide shows the present view without a save, and keeps the presentation as it is.
    [TestMethod]
    public void ASlide_ShowsTheModelWhenItsPosterIsOutOfDate()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Model3DFrame frame = scene.Presentation.Slides[0].Shapes.Shapes.AddModel3D(new MemoryStream(GlbBuilder.Cube()), TestSceneEnvironment.Box(10, 20, 100, 80), ObjectTestScene.Picture(scene));
        string poster = TestSceneEnvironment.Text(scene.BuildSlide(0));
        Turn(frame);
        long version = scene.Presentation.Version;

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.DrawImage));
        Assert.AreNotEqual(poster, TestSceneEnvironment.Text(page));
        Assert.AreEqual(version, scene.Presentation.Version);
        Assert.IsTrue(frame.IsPosterStale);

        frame.Poster = null;
        Assert.AreEqual(1, ObjectTestScene.Count(scene.BuildSlide(0), Opcode.DrawImage), "A model without a poster is drawn, not the cube of the placeholder.");
    }

    [TestMethod]
    public void ACanceledSave_Stops()
    {
        using var presentation = Presentation.Create();
        _ = MeshRasterizerTests.Add(presentation, GlbBuilder.Cube());
        using var source = new CancellationTokenSource();
        presentation.Model3DPosterRenderer = new Canceling(source);

        _ = Assert.Throws<OperationCanceledException>(() => presentation.SaveAsync(new MemoryStream(), DocumentFormat.Pptx, null, source.Token).AsTask().GetAwaiter().GetResult());
    }

    private static async Task<Presentation> SaveAsync(Presentation presentation, bool isAsync)
    {
        var stream = new MemoryStream();
        if (isAsync)
        {
            await presentation.SaveAsync(stream, DocumentFormat.Pptx);
        }
        else
        {
            presentation.Save(stream, DocumentFormat.Pptx);
        }

        return Presentation.Load(new MemoryStream(stream.ToArray()));
    }

    private sealed class Canceling(CancellationTokenSource source) : IModel3DPosterRenderer
    {
        public ReadOnlyMemory<byte>? RenderPoster(Model3DFrame frame, CancellationToken cancellationToken)
        {
            source.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }
}
