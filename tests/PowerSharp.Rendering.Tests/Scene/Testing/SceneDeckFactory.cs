// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>
/// Small decks made through the typed model, without files (T24.25.02). Every method fills the deck of an environment and returns the page that
/// shows what it made.
/// </summary>
internal static class SceneDeckFactory
{
    public const uint Red = 0xC00000;
    public const uint Green = 0x00A000;
    public const uint Blue = 0x0000C0;

    /// <summary>A slide whose layout and master each have a shape of their own, with the two <c>showMasterSp</c> switches as given.</summary>
    public static SlideBase Layering(TestSceneEnvironment scene, bool onSlide, bool onLayout)
    {
        Slide slide = scene.AddSlide();
        slide.ShowMasterShapes = onSlide;
        slide.Layout!.ShowMasterShapes = onLayout;
        _ = AddPlain(slide.Layout.Master!.Shapes.Shapes, "master", Red, x: 1);
        _ = AddPlain(slide.Layout.Shapes.Shapes, "layout", Green, x: 110);
        _ = AddPlain(slide.Shapes.Shapes, "slide", Blue, x: 220);
        return slide;
    }

    /// <summary>A layout with a decoration and a title of its own, below which its master has a decoration and a title too.</summary>
    public static SlideBase LayoutPage(TestSceneEnvironment scene, bool showMasterShapes)
    {
        SlideLayout layout = scene.AddSlide().Layout!;
        SlideMaster master = layout.Master!;
        layout.ShowMasterShapes = showMasterShapes;
        master.Shapes.Shapes.Clear();
        layout.Shapes.Shapes.Clear();
        _ = AddPlain(master.Shapes.Shapes, "master", Red, x: 1);
        _ = AddPlaceholder(master.Shapes.Shapes, "masterTitle", PlaceholderType.Title, "Master", y: 100);
        _ = AddPlain(layout.Shapes.Shapes, "layout", Green, x: 110);
        _ = AddPlaceholder(layout.Shapes.Shapes, "layoutTitle", PlaceholderType.Title, "Layout", y: 200);
        return layout;
    }

    /// <summary>The master of <see cref="LayoutPage"/>.</summary>
    public static SlideBase MasterPage(TestSceneEnvironment scene)
    {
        return ((SlideLayout)LayoutPage(scene, true)).Master!;
    }

    /// <summary>A title placeholder of a slide, with text or without; its prompt comes from the layout.</summary>
    public static SlideBase TitlePlaceholder(TestSceneEnvironment scene, string? text)
    {
        Slide slide = scene.AddSlide();
        slide.Layout!.Shapes.Shapes.Clear();
        AutoShape onLayout = AddPlaceholder(slide.Layout.Shapes.Shapes, "layoutTitle", PlaceholderType.Title, "Name the quarter");
        onLayout.Placeholder = onLayout.Placeholder!.Value with { HasCustomPrompt = true };
        AutoShape title = AddPlaceholder(slide.Shapes.Shapes, "title", PlaceholderType.Title, text);
        title.Format.Line = LineProperties.Solid(ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(2));
        return slide;
    }

    /// <summary>A layout with a footer, whose text shows only on a slide that has a footer placeholder too.</summary>
    public static SlideBase Footer(TestSceneEnvironment scene, bool isOnSlide)
    {
        Slide slide = scene.AddSlide();
        slide.Layout!.Shapes.Shapes.Clear();
        _ = AddPlaceholder(slide.Layout.Shapes.Shapes, "layoutFooter", PlaceholderType.Footer, "Layout");
        _ = AddPlain(slide.Shapes.Shapes, "own", Blue, x: 220);
        if (isOnSlide)
        {
            _ = AddPlaceholder(slide.Shapes.Shapes, "slideFooter", PlaceholderType.Footer, "Slide", y: 100);
        }

        return slide;
    }

    /// <summary>A hidden shape and a hidden group, each next to a shape that is shown.</summary>
    public static SlideBase Hidden(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        AddPlain(slide.Shapes.Shapes, "hidden", Red).IsHidden = true;
        GroupShape group = AddGroup(slide.Shapes.Shapes, "hiddenGroup");
        _ = AddPlain(group.Shapes, "inTheHiddenGroup", Green, x: 110);
        group.IsHidden = true;
        _ = AddPlain(slide.Shapes.Shapes, "shown", Blue, x: 220);
        return slide;
    }

    /// <summary>A group in a group; the outer one draws its child space at twice the size.</summary>
    public static SlideBase NestedGroups(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        GroupShape outer = AddGroup(slide.Shapes.Shapes, "outer");
        GroupShape inner = AddGroup(outer.Shapes, "inner");
        AutoShape leaf = AddPlain(inner.Shapes, "leaf", Red, x: 10, y: 10, width: 40, height: 20);
        leaf.Format.Line = LineProperties.Solid(ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(3));
        inner.Transform = GroupTransform((10, 10, 100, 100), (0, 0, 100, 100));
        outer.Transform = GroupTransform((50, 50, 400, 400), (0, 0, 200, 200));
        return slide;
    }

    /// <summary>A group whose child space starts at (50, 20) and is drawn 2 times as wide and 3 times as high.</summary>
    public static SlideBase GroupWithChildOffset(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        GroupShape group = AddGroup(slide.Shapes.Shapes, "group");
        _ = AddPlain(group.Shapes, "atTheCorner", Red, x: 50, y: 20, width: 30, height: 10);
        _ = AddPlain(group.Shapes, "inside", Blue, x: 100, y: 40, width: 60, height: 30);
        group.Transform = GroupTransform((100, 100, 400, 300), (50, 20, 200, 100));
        return slide;
    }

    /// <summary>A group of 3 : 1 with a child that lies on its side, whose length takes the scale of the height, and one that is turned by 30°, which is not sheared.</summary>
    public static SlideBase GroupWithTurnedChildren(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        GroupShape group = AddGroup(slide.Shapes.Shapes, "group");
        Turn(AddPlain(group.Shapes, "onItsSide", Red, x: 0, y: 40, width: 100, height: 20), 90);
        Turn(AddPlain(group.Shapes, "turned", Blue, x: 30, y: 10, width: 20, height: 20), 30);
        group.Transform = GroupTransform((100, 100, 300, 100), (0, 0, 100, 100));
        return slide;
    }

    /// <summary>A group turned by 90° that holds a group that is mirrored, which holds a shape turned by 30°.</summary>
    public static SlideBase TurnedGroups(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        GroupShape outer = AddGroup(slide.Shapes.Shapes, "outer");
        GroupShape inner = AddGroup(outer.Shapes, "inner");
        Turn(AddPlain(inner.Shapes, "leaf", Red, x: 10, y: 20, width: 40, height: 20), 30);
        inner.Transform = GroupTransform((20, 10, 100, 80), (0, 0, 100, 80)) with { FlipHorizontal = true };
        outer.Transform = GroupTransform((100, 100, 300, 200), (0, 0, 150, 100)) with { Rotation = Angle.FromDegrees(90) };
        return slide;
    }

    /// <summary>A rotated shape, a flipped shape and a group that is both.</summary>
    public static SlideBase RotatedAndFlipped(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Turn(AddPlain(slide.Shapes.Shapes, "turned", Red, x: 10, y: 10), 30);
        Turn(AddPlain(slide.Shapes.Shapes, "mirrored", Green, x: 130, y: 10), 0, flipHorizontal: true, flipVertical: true);
        GroupShape group = AddGroup(slide.Shapes.Shapes, "group");
        _ = AddPlain(group.Shapes, "child", Blue, x: 0, y: 0);
        group.Transform = GroupTransform((10, 100, 200, 100), (0, 0, 100, 100)) with { Rotation = Angle.FromDegrees(90), FlipHorizontal = true };
        return slide;
    }

    /// <summary>Boxes of 100 by 50 that are turned by 30°, 90°, 180° and −45°.</summary>
    public static SlideBase Rotations(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Turn(AddPlain(slide.Shapes.Shapes, "by30", Red, x: 100, y: 100), 30);
        Turn(AddPlain(slide.Shapes.Shapes, "by90", Red, x: 300, y: 100), 90);
        Turn(AddPlain(slide.Shapes.Shapes, "by180", Red, x: 500, y: 100), 180);
        Turn(AddPlain(slide.Shapes.Shapes, "byMinus45", Red, x: 700, y: 100), -45);
        return slide;
    }

    /// <summary>Every flip of a box of 100 by 50, upright in the first row and turned by 30° in the second.</summary>
    public static SlideBase Flips(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        foreach (int degrees in new[] { 0, 30 })
        {
            Turn(AddPlain(slide.Shapes.Shapes, FormattableString.Invariant($"horizontal{degrees}"), Red, x: 100, y: 100 + (5 * degrees)), degrees, flipHorizontal: true);
            Turn(AddPlain(slide.Shapes.Shapes, FormattableString.Invariant($"vertical{degrees}"), Green, x: 300, y: 100 + (5 * degrees)), degrees, flipVertical: true);
            Turn(AddPlain(slide.Shapes.Shapes, FormattableString.Invariant($"both{degrees}"), Blue, x: 500, y: 100 + (5 * degrees)), degrees, flipHorizontal: true, flipVertical: true);
        }

        return slide;
    }

    /// <summary>A slide that names no layout.</summary>
    public static SlideBase NoLayout(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        _ = AddPlain(slide.Shapes.Shapes, "alone", Red);
        slide.Layout = null;
        return slide;
    }

    /// <summary>A slide whose layout has no master; the shape of the layout is still drawn.</summary>
    public static SlideBase NoMaster(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        _ = AddPlain(slide.Shapes.Shapes, "alone", Red);
        slide.Layout = new SlideLayout(scene.Presentation);
        _ = AddPlain(slide.Layout.Shapes.Shapes, "layout", Green, x: 110);
        return slide;
    }

    /// <summary>Adds a box with a solid fill and without an outline; the lengths are points.</summary>
    public static AutoShape AddPlain(ShapeCollection shapes, string name, uint color, double x = 0, double y = 0, double width = 100, double height = 50)
    {
        AutoShape shape = TestSceneEnvironment.AddBox(shapes, name, x, y, width, height);
        shape.Format.Fill = Fill.Solid(Rgb(color));
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    public static ColorSpec Rgb(uint color)
    {
        return ColorSpec.FromSrgb((byte)(color >> 16), (byte)(color >> 8), (byte)color);
    }

    private static AutoShape AddPlaceholder(ShapeCollection shapes, string name, PlaceholderType type, string? text, double y = 0)
    {
        AutoShape shape = AddPlain(shapes, name, 0xE0E0E0, y: y, width: 400);
        shape.Placeholder = new Placeholder(type);
        TextBody body = shape.EnsureTextBody();
        if (text is not null)
        {
            while (body.Paragraphs[0].Items.Count > 0)
            {
                body.Paragraphs[0].RemoveItemAt(0);
            }

            _ = body.Paragraphs[0].AppendRun(text, new RunProperties { Size = Length.FromPoints(20), Latin = new TextFont(TestFonts.DefaultRegularFamily), Fill = Fill.Solid(Rgb(0)) });
        }

        return shape;
    }

    private static void Turn(AutoShape shape, double degrees, bool flipHorizontal = false, bool flipVertical = false)
    {
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = flipHorizontal, FlipVertical = flipVertical };
    }

    private static GroupShape AddGroup(ShapeCollection shapes, string name)
    {
        var group = new GroupShape { Name = name };
        shapes.Add(group);
        return group;
    }

    private static DeclaredGroupTransform GroupTransform((double X, double Y, double Width, double Height) frame, (double X, double Y, double Width, double Height) children)
    {
        Rect2D box = TestSceneEnvironment.Box(frame.X, frame.Y, frame.Width, frame.Height);
        Rect2D child = TestSceneEnvironment.Box(children.X, children.Y, children.Width, children.Height);
        return new DeclaredGroupTransform(new Point2D(box.X, box.Y), new Size2D(box.Width, box.Height), new Point2D(child.X, child.Y), new Size2D(child.Width, child.Height), null, null, null);
    }
}
