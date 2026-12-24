// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Objects;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Frames;

/// <summary>3D models: the poster, and the picture of a contributor in its place (T24.07.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-236")]
public sealed class Model3DTests
{
    private static Model3DFrame AddModel(TestSceneEnvironment scene)
    {
        return scene.Presentation.Slides[0].Shapes.Shapes.AddModel3D(new MemoryStream(ObjectFrameRendererTests.Glb()), TestSceneEnvironment.Box(10, 20, 100, 80), ObjectTestScene.Picture(scene));
    }

    private static ScenePage Build(TestSceneEnvironment scene, IModel3DRenderer? renderer)
    {
        return scene.BuildSlide(0, new RenderOptions { Contributors = SceneContributors.Default with { Models3D = renderer } });
    }

    [TestMethod]
    public void WithoutAContributor_ThePosterIsDrawn()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddModel(scene);

        Assert.AreEqual("DrawImage", FrameScene.Order(Build(scene, renderer: null)));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void AContributor_DrawsInPlaceOfThePoster()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Model3DFrame model = AddModel(scene);
        var renderer = new Renderer();

        ScenePage page = Build(scene, renderer);

        Assert.AreSame(model, renderer.Drawn);
        Assert.AreEqual(0, ObjectTestScene.Count(page, Opcode.DrawImage));
        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.DrawList));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void AContributorThatThrows_LeavesThePoster()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddModel(scene);

        ScenePage page = Build(scene, new Renderer(throws: true));

        Assert.AreEqual("DrawImage", FrameScene.Order(page));
        scene.Sink.AssertCodes("PS2405");
        scene.Sink.AssertArgument("PS2405", "exception", "InvalidOperationException");
    }

    private sealed class Renderer(bool throws = false) : IModel3DRenderer
    {
        public Shape? Drawn { get; private set; }

        public bool CanRender(Shape model)
        {
            return true;
        }

        public void Render(Shape model, SceneContext context, DisplayListBuilder builder)
        {
            Drawn = model;
            var square = new PathBuilder().MoveTo(default).LineTo(new(1, 0)).LineTo(new(1, 1)).Close().ToPath();
            builder.FillPath(builder.AddPath(square), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
            if (throws)
            {
                throw new InvalidOperationException();
            }
        }
    }
}
