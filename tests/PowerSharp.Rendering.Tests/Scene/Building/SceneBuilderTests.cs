// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Scene.Building;

/// <summary>The stages of a page and the emission of an element (T24.01.03, FR-SCN-040, 051, 108, 473, 512).</summary>
[TestClass]
public sealed class SceneBuilderTests
{
    [TestMethod]
    public void Build_StagesAndParts_RunInOrder()
    {
        var log = new List<string>();
        var components = new SceneComponents
        {
            Background = new TestStage(_ => log.Add("background")),
            Structure = Log("structure"),
            Effects = Log("effects"),
            Fill = Log("fill"),
            Text = Log("text"),
            Line = Log("line"),
            Links = Log("links"),
            Overlay = new TestStage(_ => log.Add("overlay")),
            Metrics = new TestStage(_ => log.Add("metrics")),
        };
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(components) };
        Slide slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Layout!.Master!.Shapes.Shapes, "master");
        _ = TestSceneEnvironment.AddBox(slide.Layout!.Shapes.Shapes, "layout");
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "slide");

        ScenePage page = scene.Build(slide);

        string[] owners = ["master", "layout", "slide"];
        string[] parts = ["structure", "effects", "fill", "line", "text", "links"];
        string[] expected = ["background", .. from owner in owners from part in parts select owner + " " + part, "metrics", "overlay"];
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', log));
        Assert.AreEqual(new ColorF(0, 0, 1, 1), page.DisplayList.Background);
        scene.Sink.AssertNone();

        TestPart Log(string name)
        {
            return new TestPart(element => log.Add(element.Shape.Name + " " + name));
        }
    }

    [TestMethod]
    public void Build_PartThrowsInsideScopes_NextShapeIsDrawnInAnIntactPage()
    {
        var bad = new TestPart(element =>
        {
            TestPart.Box.Emit(element);
            if (element.Shape.Name == "bad")
            {
                element.Builder.PushTransform(Matrix3x2.CreateTranslation(1000, 0));
                element.Builder.PushLayer(LayerParams.Default);
                element.Builder.BeginArtifact(ArtifactKind.Pagination);
                throw new FormatException();
            }
        });
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes with { Fill = bad }) };
        Slide slide = scene.AddSlide();
        AutoShape failing = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "bad", x: 10);
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "good", x: 20);

        ScenePage page = scene.Build(slide);

        TestSceneEnvironment.AssertSnapshot(page, "PartThrows");
        scene.Sink.AssertCodes("PS2414");
        Diagnostic diagnostic = scene.Sink.Only("PS2414");
        Assert.AreEqual(ElementRef.Of(failing).ToString(), diagnostic.ElementRef);
        Assert.AreEqual(0, diagnostic.Location?.PageIndex);
    }

    [TestMethod]
    public void Build_WrapperScopes_EndWithTheElement()
    {
        SceneComponents components = TestPart.Boxes with { Effects = new TestPart(element => element.Builder.PushLayer(new LayerParams(0.5f))) };
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(components) };
        Slide slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "a");
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "b", x: 5);

        CollectionAssert.AreEqual(
            "BeginElement PushLayer PushTransform FillPath PopTransform PopLayer EndElement BeginElement PushLayer PushTransform FillPath PopTransform PopLayer EndElement".Split(' '),
            Opcodes(scene.Build(slide)));
    }

    [TestMethod]
    public void Build_FiveOverlappingShapes_KeepTheirOrder()
    {
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes) };
        Slide slide = scene.AddSlide();
        for (int i = 0; i < 5; i++)
        {
            _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "box", x: 10 * (4 - i));
        }

        slide.Shapes.Shapes.Move(0, 4);

        CollectionAssert.AreEqual(slide.Shapes.Shapes.Select(shape => ElementRef.Of(shape).ToString()).ToArray(), Markers(scene.Build(slide)));
    }

    [TestMethod]
    public void Build_Group_ItsMarkerEnclosesTheChildren()
    {
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes) };
        Slide slide = scene.AddSlide();
        AutoShape a = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "a");
        AutoShape b = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "b", x: 200);
        GroupShape group = slide.Shapes.Group([a, b]);
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "c", x: 400);

        ScenePage page = scene.Build(slide);

        CollectionAssert.AreEqual(new[] { group, a, b, slide.Shapes.Shapes[1] }.Select(shape => ElementRef.Of(shape).ToString()).ToArray(), Markers(page));
        TestSceneEnvironment.AssertSnapshot(page, "Group");
    }

    [TestMethod]
    public void Build_PartsWithoutEmitter_LeaveABoxAndOneReportPerPart()
    {
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(SceneComponents.Default with { Fill = null, Text = null, Line = null }) };
        Slide slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "a");
        TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "b", x: 200).EnsureTextBody().AddParagraph("text");

        ScenePage page = scene.Build(slide);

        TestSceneEnvironment.AssertSnapshot(page, "MissingParts");
        scene.Sink.AssertCodes("PS2405", "PS2405", "PS2405");
        Assert.IsTrue(scene.Sink.Diagnostics.All(static diagnostic => !diagnostic.Message.Contains('{', StringComparison.Ordinal)), "Every placeholder has its value.");
        Assert.AreEqual(new ColorF(1, 1, 1, 1), page.DisplayList.Background);
    }

    [TestMethod]
    public void Build_PartIsMissingButNotNeeded_IsNotReported()
    {
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes with { Text = null }) };
        Slide slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "a");

        Assert.HasCount(5, Opcodes(scene.Build(slide)));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void Build_ContributorThrows_LeavesABoxAndIsReportedAsFallback()
    {
        SceneComponents components = TestPart.Boxes with { Table = new TestPart(_ => throw new FormatException()) };
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(components) };
        Slide slide = scene.AddSlide();
        slide.Shapes.Shapes.Add(new Table("http://schemas.openxmlformats.org/drawingml/2006/table"));

        string[] opcodes = Opcodes(scene.Build(slide));

        CollectionAssert.Contains(opcodes, "StrokePath");
        scene.Sink.AssertCodes("PS2405");
        scene.Sink.AssertArgument("PS2405", "exception", "FormatException");
    }

    [TestMethod]
    public void Build_OverlayThrows_KeepsThePage()
    {
        var overlay = new TestStage(page =>
        {
            page.Builder.PushLayer(LayerParams.Default);
            throw new FormatException();
        });
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes with { Overlay = overlay }) };
        Slide slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "a");

        CollectionAssert.Contains(Opcodes(scene.Build(slide)), "FillPath");
        scene.Sink.AssertCodes("PS2405");
        scene.Sink.AssertArgument("PS2405", "contributor", "overlay");
        scene.Sink.AssertArgument("PS2405", "exception", "FormatException");
    }

    [TestMethod]
    public void Build_CanceledWhileDrawing_StopsBeforeTheNextShape()
    {
        using var source = new CancellationTokenSource();
        int drawn = 0;
        var part = new TestPart(_ =>
        {
            drawn++;
            source.Cancel();
        });
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes with { Fill = part }) };
        Slide slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "a");
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "b");
        using RenderSession session = scene.NewSession();
        PageRef page = session.GetPages(PageSelection.AllSlides)[0];

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => session.BuildPage(page, source.Token));

        Assert.AreEqual(1, drawn);
    }

    private static string[] Opcodes(ScenePage page)
    {
        return [.. page.DisplayList.Commands.ToArray().Select(command => command.Opcode.ToString())];
    }

    private static string[] Markers(ScenePage page)
    {
        return [.. TestSceneEnvironment.Text(page).Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("BeginElement ", StringComparison.Ordinal)).Select(line => line["BeginElement ".Length..].Trim('"'))];
    }
}
