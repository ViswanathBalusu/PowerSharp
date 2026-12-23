// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>
/// Small decks made through the typed model, without files (T24.25.02). Every method fills the deck of an environment and returns the page that
/// shows what it made.
/// </summary>
internal static class SceneDeckFactory
{
    /// <summary>A slide whose layout and master each have a shape of their own, with the two <c>showMasterSp</c> switches as given.</summary>
    public static SlideBase Layering(TestSceneEnvironment scene, bool onSlide, bool onLayout)
    {
        Slide slide = scene.AddSlide();
        slide.ShowMasterShapes = onSlide;
        slide.Layout!.ShowMasterShapes = onLayout;
        _ = TestSceneEnvironment.AddBox(slide.Layout.Master!.Shapes.Shapes, "master", x: 1);
        _ = TestSceneEnvironment.AddBox(slide.Layout.Shapes.Shapes, "layout", x: 110);
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "slide", x: 220);
        return slide;
    }

    /// <summary>A title placeholder of a slide, with text or without.</summary>
    public static SlideBase TitlePlaceholder(TestSceneEnvironment scene, string? text)
    {
        Slide slide = scene.AddSlide();
        AutoShape title = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "title", width: 400);
        title.Placeholder = new Placeholder(PlaceholderType.Title);
        if (text is not null)
        {
            title.EnsureTextBody().SetText(text);
        }

        return slide;
    }

    /// <summary>A hidden shape and a hidden group, each next to a shape that is shown.</summary>
    public static SlideBase Hidden(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "hidden").IsHidden = true;
        GroupShape group = AddGroup(slide.Shapes.Shapes);
        _ = TestSceneEnvironment.AddBox(group.Shapes, "in the hidden group", x: 110);
        group.IsHidden = true;
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "shown", x: 220);
        return slide;
    }

    /// <summary>A group in a group; the outer one draws its child space at twice the size.</summary>
    public static SlideBase NestedGroups(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        GroupShape outer = AddGroup(slide.Shapes.Shapes);
        GroupShape inner = AddGroup(outer.Shapes);
        _ = TestSceneEnvironment.AddBox(inner.Shapes, "leaf", x: 10, y: 10, width: 40, height: 20);
        inner.Transform = GroupTransform(10, 10, 100, 100, childSize: 100);
        outer.Transform = GroupTransform(50, 50, 400, 400, childSize: 200);
        return slide;
    }

    /// <summary>A rotated shape, a flipped shape and a group that is both.</summary>
    public static SlideBase RotatedAndFlipped(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        AutoShape turned = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "turned", x: 10, y: 10);
        turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(30) };
        AutoShape mirrored = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "mirrored", x: 130, y: 10);
        mirrored.Transform = mirrored.Transform! with { FlipHorizontal = true, FlipVertical = true };
        GroupShape group = AddGroup(slide.Shapes.Shapes);
        _ = TestSceneEnvironment.AddBox(group.Shapes, "child", x: 0, y: 0);
        group.Transform = GroupTransform(10, 100, 200, 100, childSize: 100) with { Rotation = Angle.FromDegrees(90), FlipHorizontal = true };
        return slide;
    }

    /// <summary>A slide that names no layout.</summary>
    public static SlideBase NoLayout(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "alone");
        slide.Layout = null;
        return slide;
    }

    /// <summary>A slide whose layout has no master.</summary>
    public static SlideBase NoMaster(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "alone");
        slide.Layout = new SlideLayout(scene.Presentation);
        return slide;
    }

    private static GroupShape AddGroup(ShapeCollection shapes)
    {
        var group = new GroupShape();
        shapes.Add(group);
        return group;
    }

    private static DeclaredGroupTransform GroupTransform(double x, double y, double width, double height, double childSize)
    {
        Rect2D box = TestSceneEnvironment.Box(x, y, width, height);
        Rect2D child = TestSceneEnvironment.Box(0, 0, childSize, childSize);
        return new DeclaredGroupTransform(new Point2D(box.X, box.Y), new Size2D(box.Width, box.Height), new Point2D(child.X, child.Y), new Size2D(child.Width, child.Height), null, null, null);
    }
}
