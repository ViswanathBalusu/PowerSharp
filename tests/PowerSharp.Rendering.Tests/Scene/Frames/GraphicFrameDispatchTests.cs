// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Scene.Frames;

/// <summary>Graphic frames by the URI of their data (T24.07.02, FR-SCN-230).</summary>
[TestClass]
public sealed class GraphicFrameDispatchTests
{
    [TestMethod]
    public void Contributors_GetTheirFramesOnly()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        Table table = FrameScene.Add(slide, new Table(GraphicDataUriTable.TableUri));
        UnknownGraphicFrame chart = FrameScene.Add(slide, FrameScene.Chart(), x: 120);
        UnknownGraphicFrame chartEx = FrameScene.Add(slide, FrameScene.Unknown(GraphicDataUriTable.ChartExUri), x: 240);
        SmartArtFrame smartArt = FrameScene.Add(slide, new SmartArtFrame(), x: 360);
        var tables = new FrameScene.Renderer();
        var charts = new FrameScene.Renderer();
        var diagrams = new FrameScene.Renderer();

        _ = FrameScene.Build(scene, new SceneContributors(tables, charts, diagrams, null, null, null));

        CollectionAssert.AreEqual(new PowerSharp.Shapes.GraphicFrame[] { table }, tables.Drawn);
        CollectionAssert.AreEqual(new PowerSharp.Shapes.GraphicFrame[] { chart, chartEx }, charts.Drawn);
        CollectionAssert.AreEqual(new PowerSharp.Shapes.GraphicFrame[] { smartArt }, diagrams.Drawn);
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void UnknownUri_IsReportedOncePerSession()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        foreach (Slide slide in scene.Presentation.Slides)
        {
            _ = FrameScene.Add(slide, FrameScene.Unknown("urn:example:unknown"));
        }

        using RenderSession session = scene.NewSession(new RenderOptions());
        ScenePage[] pages = [.. session.GetPages(PageSelection.AllSlides).Select(page => session.BuildPage(page))];

        Assert.IsTrue(pages.All(page => FrameScene.Order(page).Length == 0));
        scene.Sink.AssertCount("PS2402", 1);
        scene.Sink.AssertArgument("PS2402", "uri", "urn:example:unknown");
    }

    [TestMethod]
    public void DecliningContributor_TakesTheFallbackChain()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = FrameScene.Add(scene.Presentation.Slides[0], FrameScene.Chart());
        var charts = new FrameScene.Renderer(can: false);

        ScenePage page = FrameScene.Build(scene, SceneContributors.Default with { Charts = charts });

        Assert.IsEmpty(charts.Drawn);
        Assert.AreEqual(string.Empty, FrameScene.Order(page));
        scene.Sink.AssertCodes("PS2405");
        scene.Sink.AssertArgument("PS2405", "contributor", "chart");
    }
}
