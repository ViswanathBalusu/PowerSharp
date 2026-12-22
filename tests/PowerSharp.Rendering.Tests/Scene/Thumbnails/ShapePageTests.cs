// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Thumbnails;

/// <summary>Vector pages of single shapes (T24.14.06, FR-SCN-387, FR-SCN-388, FR-SCN-495).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapePageTests
{
    private const double Cos30 = 0.86602540378;

    /// <summary>The tip of the callout is outside of its frame.</summary>
    [TestMethod]
    [Requirement("FR-SCN-388")]
    public void AFrame_CutsOffWhatIsOutside()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape callout = ShapeImagePageTests.AddTurned(scene, PresetShape.WedgeRectangleCallout);

        ScenePage frame = ShapeImagePageTests.Build(scene, callout, ShapeImageBounds.Frame);
        ScenePage upright = ShapeImagePageTests.Build(scene, callout, new ShapePageOptions(ShapeImageBounds.Frame, ApplyRotation: false));
        ScenePage outline = ShapeImagePageTests.Build(scene, callout, new ShapePageOptions(ShapeImageBounds.Shape, ApplyRotation: false));

        Assert.AreEqual((200 * Cos30) + 50, frame.DisplayList.PageSize.Width, 0.01);
        Assert.AreEqual(100 + (100 * Cos30), frame.DisplayList.PageSize.Height, 0.01);
        Assert.AreEqual(200, upright.DisplayList.PageSize.Width, 0.01);
        Assert.AreEqual(100, upright.DisplayList.PageSize.Height, 0.01);
        Assert.IsGreaterThan(105, outline.DisplayList.PageSize.Height);
        Assert.AreEqual(upright.DisplayList.PageSize, upright.DisplayList.Resources[upright.Commands(Opcode.PushClip).Single().AsPushClip().Path].Bounds.Size);
        Assert.IsEmpty(outline.Commands(Opcode.PushClip));
    }

    /// <summary>The matrix of the shape is that of its flips alone, whatever the groups around it do.</summary>
    [TestMethod]
    [Requirement("FR-SCN-388")]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void WithoutRotation_TheFlipsStay(bool flipped, bool inMirroredGroup)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = ShapeImagePageTests.AddTurned(scene);
        shape.Transform = shape.Transform! with { FlipHorizontal = flipped };
        if (inMirroredGroup)
        {
            AutoShape other = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "other", 400, 300);
            GroupShape group = scene.Presentation.Slides[0].Shapes.Group([shape, other]);
            group.Transform = group.Transform! with { FlipHorizontal = true };
        }

        ScenePage page = ShapeImagePageTests.Build(scene, shape, new ShapePageOptions(ShapeImageBounds.Shape, ApplyRotation: false));

        Matrix3x2 matrix = page.Commands(Opcode.PushTransform)[0].AsPushTransform(page.DisplayList.Payloads).Transform;
        int x = flipped != inMirroredGroup ? -1 : 1;
        Assert.AreEqual((x, 0f, 0f, 1f), (matrix.M11, matrix.M12, matrix.M21, matrix.M22));
        Assert.AreEqual(200, page.DisplayList.PageSize.Width, 0.01);
        Assert.AreEqual(100, page.DisplayList.PageSize.Height, 0.01);
    }

    [TestMethod]
    [Requirement("FR-SCN-388")]
    public void WithoutRotation_TheShapesOfAGroupKeepTheirs()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape child = ShapeImagePageTests.AddTurned(scene);
        AutoShape other = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "other", 400, 300);
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group([child, other]);
        SizeF upright = ShapeImagePageTests.Build(scene, group, ShapeImageBounds.Frame).DisplayList.PageSize;
        group.Transform = group.Transform! with { Rotation = Angle.FromDegrees(70) };

        ScenePage page = ShapeImagePageTests.Build(scene, group, new ShapePageOptions(ShapeImageBounds.Frame, ApplyRotation: false));

        Assert.AreEqual(upright.Width, page.DisplayList.PageSize.Width, 0.01);
        Assert.AreEqual(upright.Height, page.DisplayList.PageSize.Height, 0.01);
        Assert.AreEqual((200 * Cos30) + 50, page.Metrics.Find(ElementRef.Of(child))!.GeometryBounds.Width, 0.01);
    }

    [TestMethod]
    [Requirement("FR-SCN-387")]
    public void MarkersLinksAndTags_AreThoseOfTheSlide()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 100, 50);
        shape.EnsureTextBody().SetText("Words");
        shape.ClickAction = Hyperlink.EndShow;
        var render = new RenderOptions { Structure = StructureMode.Tagged, EmitLinks = true };

        ScenePage slide = scene.BuildSlide(0, render);
        ScenePage page = ShapeImagePageTests.Build(scene, shape, new ShapePageOptions(ShapeImageBounds.Shape), render);

        Assert.AreEqual(StructureDump.Of(slide.DisplayList, text: true), StructureDump.Of(page.DisplayList, text: true));
        Assert.AreEqual(Elements(slide), Elements(page));
        LinkQuad link = LinkRegions.Of(page.DisplayList).Single().GetQuads().Single();
        Assert.AreEqual((Vector2.Zero, new Vector2(100, 50)), (link.TopLeft, link.BottomRight));
    }

    private static string Elements(ScenePage page)
    {
        return string.Join('\n', TestSceneEnvironment.Text(page).Split('\n').Select(static line => line.Trim()).Where(static line => line.StartsWith("BeginElement", StringComparison.Ordinal)));
    }

    /// <summary>On the slide the group makes its shapes an artifact.</summary>
    [TestMethod]
    [Requirement("FR-SCN-387")]
    public void AShapeOfADecorativeGroup_IsAnArtifact()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        AutoShape shape = TestSceneEnvironment.AddBox(shapes, "a");
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group([shape, TestSceneEnvironment.AddBox(shapes, "b", 200)]);
        group.IsDecorative = true;

        ScenePage page = ShapeImagePageTests.Build(scene, shape, new ShapePageOptions(), new RenderOptions { Structure = StructureMode.Tagged });

        Assert.Contains("Artifact Layout", StructureDump.Of(page.DisplayList));
    }

    [TestMethod]
    [Requirement("FR-SCN-387")]
    public void ATableAndAPicture_HavePages()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 50], [40], frameWidth: 400);
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureFrame picture = PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null)));

        ScenePage tablePage = table.BuildScene(new ShapePageOptions(ShapeImageBounds.Shape));
        ScenePage picturePage = ShapeImagePageTests.Build(scene, picture, ShapeImageBounds.Shape);

        Assert.AreEqual(150, tablePage.DisplayList.PageSize.Width, 0.01);
        Assert.AreEqual("Table Part Part", string.Join(' ', tablePage.Metrics.Elements.Select(static element => element.Kind)));
        Assert.AreEqual(0, tablePage.Metrics.Elements[1].GeometryBounds.X, 0.01);
        Assert.AreEqual(new SizeF(200, 100), picturePage.DisplayList.PageSize);
        Assert.AreEqual(new Matrix3x2(200, 0, 0, 100, 0, 0), PictureScene.ImageToPage(picturePage));
    }

    [TestMethod]
    [Requirement("FR-SCN-495")]
    public void EntryPoints_GiveThePageOfTheSession()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = ShapeImagePageTests.AddTurned(scene);
        using var session = RenderSession.Create(scene.Presentation);
        ScenePage expected = session.BuildShapePage(ElementRef.Of(shape));

        Assert.AreEqual(TestSceneEnvironment.Text(expected), TestSceneEnvironment.Text(shape.BuildScene()));
        Assert.AreEqual(TestSceneEnvironment.Text(expected), PowerSharp.Graphics.Debug.DisplayListTextWriter.ToText(shape.BuildDisplayList()));
    }

    [TestMethod]
    [Requirement("FR-SCN-387")]
    public void WhatIsNoShape_IsRefused()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        using RenderSession session = scene.NewSession();

        _ = Assert.ThrowsExactly<ArgumentException>(() => session.BuildShapePage(ElementRef.Of(scene.Presentation.Slides[0])));
        _ = Assert.ThrowsExactly<ArgumentException>(() => session.BuildShapePage(ElementRef.Of(shape), new ShapePageOptions((ShapeImageBounds)9)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => session.BuildShapePage(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => session.BuildPage(new PageRef(ScenePageKind.ShapeImage, 0, ElementRef.Of(shape))));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new AutoShape().BuildScene());
    }
}
