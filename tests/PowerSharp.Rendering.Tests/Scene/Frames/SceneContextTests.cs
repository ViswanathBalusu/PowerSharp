// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene.Frames;

[TestClass]
public sealed class SceneContextTests
{
    [TestMethod]
    public void Contributor_ReceivesTransformColorMapAndToken_AndReportsParts()
    {
        using var cancellation = new CancellationTokenSource();
        var fake = new FakeRenderer();
        List<SubElementMetrics>? collected = null;
        var components = new SceneComponents
        {
            Table = new TestPart(element => Assert.IsTrue(SceneContext.Render(element, fake, (GraphicFrame)element.Shape))),
            Metrics = new TestStage(page => collected = [.. page.SubElements]),
        };
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(components) };
        Slide slide = scene.AddSlide();
        var table = new Table([new Length(1_270_000)], [new Length(635_000)]);
        Rect2D box = TestSceneEnvironment.Box(10, 20, 100, 50);
        table.DeclaredTransform = new DeclaredTransform(box.Location, box.Size, null, null, null);
        slide.Shapes.Shapes.Add(table);

        using RenderSession session = scene.NewSession(new RenderOptions { ColorMode = OutputColorMode.Grayscale, Structure = StructureMode.None });
        ScenePage page = session.BuildPage(new PageRef(ScenePageKind.Slide, 0, ElementRef.Of(slide)), cancellation.Token);

        Assert.IsNotNull(fake.Context);
        Assert.AreEqual(new Vector2(10, 20), Vector2.Transform(Vector2.Zero, fake.Context.FrameTransform));
        Assert.AreEqual(ThemeColorSlot.Light1, fake.Context.ColorMap.Background1);
        Assert.AreEqual(ThemeColorSlot.Dark1, fake.Context.Theme.ColorMap.Text1);
        Assert.AreEqual(cancellation.Token, fake.Context.CancellationToken);
        Assert.AreEqual(OutputColorMode.Grayscale, fake.Context.ColorMode);
        Assert.AreEqual(new RectangleF(11, 22, 3, 4), collected!.Single().GeometryBounds);
        Assert.HasCount(1, page.DisplayList.Commands.ToArray().Where(command => command.Opcode == Opcode.DrawList));
    }

    [TestMethod]
    public void Default_HasTheRenderersOfTheLibrary()
    {
        SceneContributors contributors = new RenderOptions().Contributors;

        Assert.AreSame(SceneContributors.Default, contributors);
        Assert.IsNotNull(contributors.Math);
        Assert.AreEqual(new SceneContributors(null, null, null, contributors.Math, null, null), contributors);
    }

    private sealed class FakeRenderer : IGraphicFrameRenderer
    {
        public SceneContext? Context { get; private set; }

        public bool CanRender(GraphicFrame frame)
        {
            return frame is Table;
        }

        public void Render(GraphicFrame frame, SceneContext context, DisplayListBuilder builder)
        {
            Context = context;
            context.ReportSubElement(ElementRef.Of(frame), new RectangleF(1, 2, 3, 4));
            builder.PushLayer(PowerSharp.Graphics.Layers.LayerParams.Default);
            builder.PopLayer();
        }
    }
}
