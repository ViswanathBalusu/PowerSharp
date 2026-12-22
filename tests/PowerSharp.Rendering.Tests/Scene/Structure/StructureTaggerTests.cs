// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Tagging;

[TestClass]
public sealed class StructureTaggerTests
{
    private static readonly RenderOptions s_tagged = new() { Structure = StructureMode.Tagged };

    private static SceneComponents Components => TestPart.Boxes with
    {
        Structure = StructureTagger.Instance,
        PageStructure = StructureTagger.Instance,
    };

    [TestMethod]
    public void Build_ThreeShapes_HasTheGoldenTree()
    {
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(Components) };
        ShapeCollection shapes = scene.AddSlide().Shapes.Shapes;
        AutoShape title = shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(0, 0, 100, 50), "Plan");
        title.Placeholder = new Placeholder(PlaceholderType.Title);
        AutoShape picture = TestSceneEnvironment.AddBox(shapes, "figure", 0, 100);
        picture.AltText = "A square";
        picture.AltTextTitle = "Square";
        _ = TestSceneEnvironment.AddBox(shapes, "plain", 0, 200);

        ScenePage page = scene.BuildSlide(0, s_tagged);

        Assert.AreEqual(
            "Sect title=\"Plan\"\n  H1 lang=\"en-US\"\n  Figure title=\"Square\" alt=\"A square\"\n  Figure\n",
            StructureDump.Of(page.DisplayList));
    }

    [TestMethod]
    public void Build_SlideWithoutTitle_IsNamedByItsNumber()
    {
        using var scene = new TestSceneEnvironment(slides: 3) { Builder = new SceneBuilder(Components) };

        Assert.AreEqual("Sect title=\"Slide 3\"\n", StructureDump.Of(scene.BuildSlide(2, s_tagged).DisplayList));
    }

    [TestMethod]
    public void Build_Effects_AreInsideTheTagInsideTheMarker()
    {
        SceneComponents components = Components with { Effects = new TestPart(element => element.Builder.PushLayer(LayerParams.Default)) };
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(components) };
        _ = TestSceneEnvironment.AddBox(scene.AddSlide().Shapes.Shapes, "a");

        Opcode[] opcodes = [.. scene.BuildSlide(0, s_tagged).DisplayList.Commands.ToArray().Select(command => command.Opcode)];

        CollectionAssert.AreEqual(
            new[]
            {
                Opcode.BeginTag, Opcode.BeginElement, Opcode.BeginTag, Opcode.PushLayer, Opcode.PushTransform, Opcode.FillPath,
                Opcode.PopTransform, Opcode.PopLayer, Opcode.EndTag, Opcode.EndElement, Opcode.EndTag,
            },
            opcodes);
    }

    [TestMethod]
    public void Build_Untagged_HasNoTags()
    {
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(Components) };
        _ = TestSceneEnvironment.AddBox(scene.AddSlide().Shapes.Shapes, "a");

        Assert.AreEqual(string.Empty, StructureDump.Of(scene.BuildSlide(0).DisplayList));
    }
}
