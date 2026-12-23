// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Overlay;

/// <summary>The overlay changes neither the metrics nor the structure of a page (T24.17.02, FR-SCN-432, FR-SCN-433, RR-SCN-017).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OverlayIsolationTests
{
    [TestMethod]
    [Requirement("FR-SCN-433")]
    [Requirement("RR-SCN-017")]
    public void TheOverlay_IsAnIsolatedLayerInALayoutArtifact_AndLeavesMetricsAndStructure()
    {
        using TestSceneEnvironment scene = Deck();

        ScenePage without = scene.BuildSlide(0);
        ScenePage with = scene.BuildSlide(0, new RenderOptions { Overlay = new Overlay(static builder => Draw(builder)) });

        string text = TestSceneEnvironment.Text(with);
        Assert.Contains("isolated", text);
        Assert.AreEqual(
            "BeginArtifact PushLayer DrawList PopLayer EndArtifact",
            string.Join(' ', with.DisplayList.Commands.ToArray().TakeLast(5).Select(static command => command.Opcode)));
        Assert.AreEqual(
            ArtifactKind.Layout,
            with.DisplayList.Commands.ToArray().Last(static command => command.Opcode == Opcode.BeginArtifact).AsBeginArtifact().Kind);
        Assert.AreEqual(MetricsSerializer.ToText(without.Metrics), MetricsSerializer.ToText(with.Metrics));
        // The structure of the page is as it was; the overlay adds only an artifact, which is no part of it.
        Assert.AreEqual(
            StructureDump.Of(without.DisplayList, text: true, attributes: true) + "Artifact Layout\n",
            StructureDump.Of(with.DisplayList, text: true, attributes: true));
    }

    [TestMethod]
    [Requirement("FR-SCN-433")]
    [DataRow("tag")]
    [DataRow("element")]
    [DataRow("nested")]
    public void AnOverlayThatAsksForStructure_IsReportedAndLeftOut(string kind)
    {
        using TestSceneEnvironment scene = Deck();
        var overlay = new Overlay(builder =>
        {
            Draw(builder);
            if (kind == "tag")
            {
                builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.P)));
                builder.EndTag();
            }
            else if (kind == "element")
            {
                builder.BeginElement("shape/1");
                builder.EndElement();
            }
            else
            {
                DisplayListBuilder inner = builder.BeginSubList();
                inner.BeginElement("shape/1");
                inner.EndElement();
                builder.DrawList(inner.EndSubList());
            }
        });

        ScenePage without = scene.BuildSlide(0);
        ScenePage with = scene.BuildSlide(0, new RenderOptions { Overlay = overlay });

        Assert.AreEqual(TestSceneEnvironment.Text(without), TestSceneEnvironment.Text(with));
        scene.Sink.AssertCount("PS2405", 1);
    }

    private static TestSceneEnvironment Deck()
    {
        var scene = new TestSceneEnvironment(slides: 1);
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "content");
        return scene;
    }

    private static void Draw(DisplayListBuilder builder)
    {
        var triangle = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(10, 0)).LineTo(new Vector2(0, 10)).Close().ToPath();
        builder.FillPath(builder.AddPath(triangle), builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 1))));
    }

    private sealed class Overlay(Action<DisplayListBuilder> render) : ISceneOverlay
    {
        public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
        {
            render(builder);
        }
    }
}
