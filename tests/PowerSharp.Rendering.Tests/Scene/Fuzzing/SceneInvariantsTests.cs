// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Fuzz.Scene;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Fuzzing;

/// <summary>Each check of the scene fuzz target finds a page that breaks it (T24.28.02).</summary>
[TestClass]
[Requirement("TR-SCN-018")]
[Requirement("FR-SCN-048")]
[Requirement("FR-SCN-510")]
public sealed class SceneInvariantsTests
{
    private static readonly SizeF s_size = new(200, 100);

    [TestMethod]
    public void BuiltPage_HoldsThem()
    {
        using TestSceneEnvironment scene = CreateNestedGroups(3);
        ScenePage page = scene.BuildSlide(0);

        SceneInvariants.Check(page, SceneLimits.Default, scene.Presentation);

        // Four boxes in three groups.
        SceneInvariants.Check(page, new SceneLimits(MaxGroupDepth: 3, MaxShapesPerPage: 7), scene.Presentation);
    }

    [TestMethod]
    public void OpenScope_IsFound()
    {
        var payloads = new CommandPayloadWriter();
        AssertBroken("not balanced", Create([payloads.PushTransform(Matrix3x2.Identity)], payloads));
        AssertBroken("not balanced", Create([payloads.PushTransform(Matrix3x2.Identity), Command.PopLayer()], payloads));
    }

    [TestMethod]
    public void OpenScopeOfASubList_IsFound()
    {
        var payloads = new CommandPayloadWriter();
        var subList = new SubList([payloads.PushTransform(Matrix3x2.Identity)], payloads.Build(), 1);

        AssertBroken("sub-list 0", Create([], new CommandPayloadWriter(), subLists: [subList]));
    }

    [TestMethod]
    public void Limits_AreChecked()
    {
        using TestSceneEnvironment scene = CreateNestedGroups(3);
        ScenePage page = scene.BuildSlide(0);

        AssertBroken("commands", page, new SceneLimits(MaxCommandsPerPage: page.DisplayList.CommandCount - 1));
        AssertBroken("shapes", page, new SceneLimits(MaxShapesPerPage: 4));
        AssertBroken("nest 3 deep", page, new SceneLimits(MaxGroupDepth: 2), scene.Presentation);
    }

    [TestMethod]
    public void NestedZooms_AreCounted()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        for (int i = 0; i < 2; i++)
        {
            _ = scene.Presentation.Slides[i].Shapes.Shapes.AddSlideZoom(scene.Presentation.Slides[i + 1], TestSceneEnvironment.Box(10, 20, 160, 90));
        }

        var limits = new SceneLimits(MaxZoomDepth: 2);
        ScenePage page = scene.BuildSlide(0, new RenderOptions { RenderZoomTargetsLive = true, Limits = limits });

        Assert.AreEqual(2, page.ZoomDepth);
        SceneInvariants.Check(page, limits, scene.Presentation);
        AssertBroken("2 deep in zooms", page, new SceneLimits(MaxZoomDepth: 1));
        Assert.AreEqual(0, scene.BuildSlide(0).ZoomDepth);
    }

    [TestMethod]
    public void NumbersThatAreNotFinite_AreFound()
    {
        var payloads = new CommandPayloadWriter();
        AssertBroken("transform", Create([payloads.PushTransform(new Matrix3x2(1, 0, 0, float.NaN, 0, 0)), Command.PopTransform()], payloads));
        payloads = new CommandPayloadWriter();
        AssertBroken("image", Create([payloads.DrawImage(default, Matrix3x2.CreateTranslation(float.PositiveInfinity, 0), new RectangleF(0, 0, 1, 1), default, 1)], payloads));
        AssertBroken("bounds of a command", Create([payloads.DrawImage(default, Matrix3x2.Identity, new RectangleF(0, 0, 1, 1), default, 1)], payloads, bounds: [new RectangleF(0, 0, float.PositiveInfinity, 1)]));

        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        ScenePage built = scene.BuildSlide(0);
        ElementMetrics element = built.Metrics.Find(ElementRef.Of(box))! with { VisualBounds = new RectangleF(float.NaN, 0, 1, 1) };
        AssertBroken("are not finite", new ScenePage(built.Page, built.DisplayList, new SceneMetrics([element], s_size)));
    }

    [TestMethod]
    public void SlowPage_IsFound()
    {
        SceneInvariants.CheckTime(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => SceneInvariants.CheckTime(TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(2)));
        Assert.AreEqual("The page took 2.500 s; the budget is 2.000 s.", exception.Message);
    }

    [TestMethod]
    public void CodeWithoutADescriptor_IsFound()
    {
        using TestSceneEnvironment scene = CreateNestedGroups(3);
        _ = scene.BuildSlide(0, new RenderOptions { Limits = new SceneLimits(MaxGroupDepth: 1) });
        Diagnostic known = scene.Sink.Diagnostics[0];
        SceneInvariants.CheckCode(known);

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => SceneInvariants.CheckCode(known with { Code = DiagnosticCode.Parse("PS2499") }));
        Assert.Contains("PS2499", exception.Message);
    }

    // Two boxes in the innermost of groups that each hold the next one and a box.
    private static TestSceneEnvironment CreateNestedGroups(int depth)
    {
        var scene = new TestSceneEnvironment(slides: 1);
        ShapeTree shapes = scene.Presentation.Slides[0].Shapes;
        Shape first = TestSceneEnvironment.AddBox(shapes.Shapes, "first", 10, 10);
        Shape second = TestSceneEnvironment.AddBox(shapes.Shapes, "second", 200, 10);
        GroupShape group = shapes.Group([first, second]);
        for (int i = 1; i < depth; i++)
        {
            group = shapes.Group([group, TestSceneEnvironment.AddBox(shapes.Shapes, "beside", 10, 100)]);
        }

        return scene;
    }

    private static ScenePage Create(Command[] commands, CommandPayloadWriter payloads, ColorF? background = null, RectangleF[]? bounds = null, SubList[]? subLists = null)
    {
        var resources = new DisplayListResources<Path, Paint, StrokeStyle, object, object, SubList, object, object>(
            ResourceTable.Empty<PathId, Path>(),
            ResourceTable.Empty<PaintId, Paint>(),
            ResourceTable.Empty<StrokeId, StrokeStyle>(),
            ResourceTable.Empty<ImageId, object>(),
            ResourceTable.Empty<GlyphRunId, object>(),
            ResourceTable.Create<SubListId, SubList>(subLists ?? []),
            ResourceTable.Empty<LinkId, object>(),
            ResourceTable.Empty<TagId, object>());
        var list = new DisplayList(s_size, background, default, commands, bounds ?? [], resources, payloads.Build());
        return new ScenePage(default, list, new SceneMetrics([], s_size));
    }

    private static void AssertBroken(string expected, ScenePage page, SceneLimits? limits = null, Presentation? presentation = null)
    {
        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => SceneInvariants.Check(page, limits ?? SceneLimits.Default, presentation));
        Assert.Contains(expected, exception.Message);
    }
}
