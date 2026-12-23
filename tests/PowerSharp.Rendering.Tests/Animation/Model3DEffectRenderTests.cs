// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Animation;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Objects;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>Effects of 3D models on the picture of their frame. The names of the attributes are those of effects that PowerPoint 16.0 (build 20625) made.</summary>
[TestClass]
[Requirement("RR-ANI-016")]
[Requirement("FR-ANI-182")]
public sealed class Model3DEffectRenderTests
{
    private const string Attribute = "3d.view.rotation.y";

    [TestMethod]
    [DataRow("arrive", 0.5, 0.9, "3d.object.scale.x", "3d.object.scale.y")]
    [DataRow("turntable", 1.0, 1.0, "3d.view.rotation.y", "3d.view.rotation.y")]
    [DataRow("jump", 1.0, 0.25, "3d.object.translation.y", "3d.object.rotation.y")]
    public void Effect_IsDrawnOnThePictureAndReportedOnce(string name, double progress, double value, string first, string second)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Model3DFrame frame = AddModel(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 200, 100);
        var attributes = new Dictionary<string, AnimatedValue> { [Attribute] = new(10) };
        attributes[first] = new AnimatedValue(value);
        attributes[second] = new AnimatedValue(value);
        var state = new TargetAnimationState { OtherAttributes = attributes, Filter = progress < 1 ? new FilterState(FilterKind.Fade, null, null, progress, IsOut: false, 1) : null };
        RenderOptions options = AnimatedSceneProbe.Options((frame, state)) with { Contributors = SceneContributors.Default with { Models3D = new PictureOfModel() } };

        ScenePage page = scene.BuildSlide(0, options);

        TestSceneEnvironment.AssertSnapshot(page, name);
        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.DrawList));
        Assert.AreEqual(progress < 1 ? 1 : 0, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
        Assert.AreEqual(1, scene.Sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS2018"));
    }

    [TestMethod]
    public void OtherEffectsOfAModel_ReportNothing()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Model3DFrame frame = AddModel(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 200, 100);

        _ = scene.BuildSlide(0, AnimatedSceneProbe.Options((frame, new TargetAnimationState { Opacity = 0.5 })));

        Assert.IsFalse(scene.Sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2018"));
    }

    internal static Model3DFrame AddModel(ShapeCollection shapes, double x, double y, double width, double height)
    {
        return shapes.AddModel3D(new MemoryStream(Cube()), TestSceneEnvironment.Box(x, y, width, height));
    }

    /// <summary>Draws a square in place of the picture, so that the snapshots do not depend on how posters are drawn.</summary>
    internal sealed class PictureOfModel : IModel3DRenderer
    {
        public bool CanRender(Shape model)
        {
            return true;
        }

        public void Render(Shape model, SceneContext context, DisplayListBuilder builder)
        {
            var square = new PathBuilder().MoveTo(default).LineTo(new(1, 0)).LineTo(new(1, 1)).LineTo(new(0, 1)).Close().ToPath();
            builder.FillPath(builder.AddPath(square), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
        }
    }

    // The least that a model needs: the bounds of its points.
    private static byte[] Cube()
    {
        byte[] text = Encoding.ASCII.GetBytes(/*lang=json*/ """{"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],"meshes":[{"primitives":[{"attributes":{"POSITION":0}}]}],"accessors":[{"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,1]}]}""");
        Array.Resize(ref text, (text.Length + 3) / 4 * 4);
        text.AsSpan().Replace((byte)0, (byte)' ');
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("glTF"u8);
        writer.Write(2);
        writer.Write(20 + text.Length);
        writer.Write(text.Length);
        writer.Write("JSON"u8);
        writer.Write(text);
        writer.Flush();
        return stream.ToArray();
    }
}
