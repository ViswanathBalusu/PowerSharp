// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Tags;
using PowerSharp.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>The Figure tags of media, objects, ink and zooms (T15.15.08, RR-MED-016).</summary>
[TestClass]
public sealed class ObjectStructureTaggerTests
{
    [TestMethod]
    public void EveryObject_IsAFigureWithItsAlternativeText()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        PowerSharp.Shapes.ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        shapes.AddInk([ObjectTestScene.Trace(ObjectTestScene.Brush(), (10, 10, null), (20, 20, null))]).AltText = "ink";
        shapes.AddSlideZoom(scene.Presentation.Slides[1], TestSceneEnvironment.Box(0, 0, 90, 50)).AltText = "zoom";
        shapes.AddOleObject(ObjectTestScene.Link, "Excel.Sheet.12", TestSceneEnvironment.Box(0, 60, 90, 50)).AltText = "ole";
        shapes.AddModel3D(new MemoryStream(ObjectFrameRendererTests.Glb()), TestSceneEnvironment.Box(0, 120, 90, 50)).AltText = "model";
        scene.Presentation.Slides[0].Controls.AddWindowsMediaPlayer(TestSceneEnvironment.Box(100, 0, 90, 50), ObjectTestScene.Link).Name = "player";

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Structure = StructureMode.Tagged });

        StructureTag[] figures = [.. Enumerable.Range(0, page.DisplayList.Resources.Tags.Count).Select(i => (StructureTag)page.DisplayList.Resources.Tags[new PowerSharp.Graphics.Resources.TagId(i)]).Where(static tag => tag.Role == StructureRole.Figure)];
        Assert.AreEqual("ink,model,ole,player,zoom", string.Join(',', figures.Select(static tag => tag.AlternateText).Order(StringComparer.Ordinal)));
    }
}
