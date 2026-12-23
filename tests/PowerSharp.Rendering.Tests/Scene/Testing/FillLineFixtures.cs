// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>The fixtures of the groups "fills" and "lines" (T24.25.04, TR-SCN-005, TR-SCN-006). Boxes are 100 by 50 points and 150 apart, the first at (50, 50).</summary>
internal static class FillLineFixtures
{
    /// <summary>The types of arrowheads that draw something.</summary>
    public static readonly LineEndType[] Heads = [LineEndType.Triangle, LineEndType.Stealth, LineEndType.Diamond, LineEndType.Oval, LineEndType.Arrow];

    private static readonly double[] s_angles = [0, 45, 90, 210];

    // Three stops with different ends are drawn as they are declared; other lists get stops that follow the ramp of PowerPoint.
    private static readonly GradientStop[] s_stops = [Stop(0, 0xFF0000), Stop(40, 0x00FF00), Stop(100, 0x0000FF)];

    private static readonly LineProperties s_noLine = new(fill: Fill.None);

    public static IReadOnlyList<CatalogFixture> All { get; } =
    [
        new("fills", "Solid", static scene => Row(scene, PresetShape.Rectangle, [
            ("opaque", Fill.Solid(Rgb(0xFF8000))),
            ("translucent", Fill.Solid(Rgb(0xFF8000).WithAlpha(new Ratio(25_000)))),
            ("none", Fill.None)])),
        new("fills", "PathModes", static scene => Row(scene, PresetShape.Can, [("can", Fill.Solid(Rgb(0x6496C8)))])),
        new("fills", "Linear", static scene => Linear(scene, false)),
        new("fills", "Linear_Scaled", static scene => Linear(scene, true)),
        new("fills", "Linear_TwoStops", static scene => Row(scene, PresetShape.Rectangle, [("ramp", Fill.LinearGradient(default, Stop(0, 0x000000), Stop(100, 0xFFFFFF)))])),
        new("fills", "Linear_TileRectangle", static scene => Row(scene, PresetShape.Rectangle, [
            ("half", LinearIn(50, 0, 0, 0)),
            ("double", LinearIn(0, 0, -100, 0))])),
        new("fills", "RotateWithShape", RotateWithShape),
        new("fills", "Path_Circle", static scene => Path(scene, PathShadeKind.Circle, PresetShape.Rectangle)),
        new("fills", "Path_Rectangle", static scene => Path(scene, PathShadeKind.Rectangle, PresetShape.Rectangle)),
        new("fills", "Path_Shape", static scene => Row(scene, PresetShape.Rectangle, [
            ("rectangle", PathFill(PathShadeKind.Shape, null)),
            ("ellipse", PathFill(PathShadeKind.Shape, null)),
            ("triangle", PathFill(PathShadeKind.Shape, null))], [PresetShape.Rectangle, PresetShape.Ellipse, PresetShape.Triangle])),
        new("fills", "Pattern", Pattern),
        new("fills", "Picture", Picture),
        new("fills", "Group", GroupFill),
        new("lines", "dash-custom", CustomDashes),
        new("lines", "inset", Inset),
        .. Heads.Select(static type => new CatalogFixture("lines", "arrow-" + type, scene => Arrowheads(scene, type))),
        new("lines", "arrow-paths", ArrowPaths),
    ];

    private static ColorSpec Rgb(uint color)
    {
        return SceneDeckFactory.Rgb(color);
    }

    private static GradientStop Stop(int percent, uint color)
    {
        return new GradientStop(new Ratio(percent * 1000), Rgb(color));
    }

    /// <summary>Adds a box for each fill, next to each other.</summary>
    private static Slide Row(TestSceneEnvironment scene, PresetShape preset, (string Name, Fill Fill)[] fills, PresetShape[]? presets = null)
    {
        Slide slide = scene.AddSlide();
        for (int i = 0; i < fills.Length; i++)
        {
            _ = Add(slide, fills[i].Name, presets?[i] ?? preset, 50 + (150 * i), 50, fills[i].Fill);
        }

        return slide;
    }

    private static AutoShape Add(Slide slide, string name, PresetShape preset, double x, double y, Fill fill, LineProperties? line = null, double width = 100, double height = 50)
    {
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(x, y, width, height));
        shape.Name = name;
        shape.Format.Fill = fill;
        shape.Format.Line = line ?? s_noLine;
        return shape;
    }

    private static Slide Linear(TestSceneEnvironment scene, bool isScaled)
    {
        return Row(scene, PresetShape.Rectangle, [.. s_angles.Select(angle => (
            FormattableString.Invariant($"by{angle}"),
            (Fill)new GradientFill(s_stops, new LinearShading(Angle.FromDegrees(angle), isScaled), null, TileFlip.None, null)))]);
    }

    private static GradientFill LinearIn(int left, int top, int right, int bottom)
    {
        return new GradientFill(s_stops, new LinearShading(default, false), PictureScene.Percent(left, top, right, bottom), TileFlip.None, null);
    }

    /// <summary>A gradient from left to right in boxes that are turned by 90° and mirrored; the switch is on, off and not declared.</summary>
    private static Slide RotateWithShape(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        bool?[] switches = [true, false, null];
        string[] names = ["turns", "stays", "undeclared"];
        for (int i = 0; i < switches.Length; i++)
        {
            AutoShape shape = Add(slide, names[i], PresetShape.Rectangle, 50 + (150 * i), 50, new GradientFill(s_stops, new LinearShading(default, false), null, TileFlip.None, switches[i]));
            shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(90), FlipHorizontal = true };
        }

        return slide;
    }

    private static GradientFill PathFill(PathShadeKind kind, RectCorner? corner)
    {
        return Fill.PathGradient(kind, corner is { } from ? GradientFocus.FromCorner(from) : GradientFocus.Center, s_stops);
    }

    private static Slide Path(TestSceneEnvironment scene, PathShadeKind kind, PresetShape preset)
    {
        return Row(scene, preset, [("center", PathFill(kind, null)), .. Enum.GetValues<RectCorner>().Select(corner => (corner.ToString(), (Fill)PathFill(kind, corner)))]);
    }

    /// <summary>A pattern in an upright box, in a turned one, whose pattern stays on the page, and of a preset that is not known.</summary>
    private static Slide Pattern(TestSceneEnvironment scene)
    {
        Slide slide = Row(scene, PresetShape.Rectangle, [
            ("upright", Fill.Pattern(PresetPattern.DarkVertical, Rgb(0xC00000), Rgb(0xFFFF00))),
            ("turned", Fill.Pattern(PresetPattern.DarkVertical, Rgb(0xC00000), Rgb(0xFFFF00))),
            ("unknown", new PatternFill(PresetPattern.Unknown, Rgb(0xC00000), Rgb(0xFFFF00), "stripes"))]);
        Shape turned = slide.Shapes.Shapes.Single(static shape => shape.Name == "turned");
        turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(30) };
        return slide;
    }

    /// <summary>A picture of 40 by 20 pixels, which are 30 by 15 points, stretched and tiled.</summary>
    private static Slide Picture(TestSceneEnvironment scene)
    {
        var blip = new Blip(PictureScene.AddImage(scene, 40, 20));
        var tile = new TileMode(Length.FromPoints(10), Length.FromPoints(5), new Ratio(50_000), Ratio.One, TileFlip.None, RectAlignment.TopLeft);
        return Row(
            scene,
            PresetShape.Rectangle,
            [
                ("stretched", new PictureFill(blip, mode: new StretchMode(null))),
                ("inset", new PictureFill(blip, mode: new StretchMode(PictureScene.Percent(25, 0, 0, 50)))),
                ("clipped", new PictureFill(blip, mode: new StretchMode(null))),
                ("tiled", new PictureFill(blip, mode: tile)),
            ],
            [PresetShape.Rectangle, PresetShape.Rectangle, PresetShape.Triangle, PresetShape.Rectangle]);
    }

    /// <summary>One gradient over the box of a group, which reaches from 50 to 300; the second child is turned by 180° and lies in a group of its own.</summary>
    private static Slide GroupFill(TestSceneEnvironment scene)
    {
        Slide slide = Row(scene, PresetShape.Rectangle, [("left", Fill.Group), ("right", Fill.Group)]);
        Shape[] children = [.. slide.Shapes.Shapes];
        children[1].Transform = children[1].Transform! with { Rotation = Angle.FromDegrees(180) };
        GroupShape inner = slide.Shapes.Group([children[1], Add(slide, "red", PresetShape.Rectangle, 200, 50, Fill.Solid(Rgb(0xC00000)), height: 10)]);
        inner.Name = "inner";
        inner.Format.Fill = Fill.Group;
        GroupShape outer = slide.Shapes.Group([children[0], inner]);
        outer.Name = "outer";
        outer.Format.Fill = Fill.LinearGradient(default, s_stops);
        return slide;
    }

    /// <summary>Dashes of 3 and 0.5 widths with gaps of 1 and 2 widths, with each cap, on a line and a rectangle.</summary>
    private static Slide CustomDashes(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        LineDash dash = LineDash.Custom([new DashStop(new Ratio(300_000), new Ratio(100_000)), new DashStop(new Ratio(50_000), new Ratio(200_000))]);
        LineCap[] caps = [LineCap.Flat, LineCap.Square, LineCap.Round];
        for (int i = 0; i < caps.Length; i++)
        {
            var line = new LineProperties(Length.FromPoints(4), caps[i], fill: Fill.Solid(Rgb(0)), dash: dash);
            _ = Add(slide, $"line{caps[i]}", PresetShape.Line, 50, 50 + (100 * i), Fill.None, line, height: 0);
            _ = Add(slide, $"box{caps[i]}", PresetShape.Rectangle, 200, 50 + (100 * i), Fill.None, line);
        }

        return slide;
    }

    /// <summary>A line of 6 points inside of a rectangle, and on an open line to the right and one to the left.</summary>
    private static Slide Inset(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        var line = new LineProperties(Length.FromPoints(6), alignment: PenAlignment.Inset, fill: Fill.Solid(Rgb(0)));
        _ = Add(slide, "box", PresetShape.Rectangle, 50, 50, Fill.None, line);
        _ = Add(slide, "toTheRight", PresetShape.Line, 200, 50, Fill.None, line, height: 0);
        AutoShape back = Add(slide, "toTheLeft", PresetShape.Line, 350, 50, Fill.None, line, height: 0);
        back.Transform = back.Transform! with { Rotation = Angle.FromDegrees(180) };
        return slide;
    }

    /// <summary>A row for each width of the head and a column for each length; the lines are 4 points wide and the heads lie at their ends.</summary>
    private static Slide Arrowheads(TestSceneEnvironment scene, LineEndType type)
    {
        Slide slide = scene.AddSlide();
        foreach (LineEndSize width in Enum.GetValues<LineEndSize>())
        {
            foreach (LineEndSize length in Enum.GetValues<LineEndSize>())
            {
                var line = new LineProperties(Length.FromPoints(4), fill: Fill.Solid(Rgb(0)), tail: new LineEnd(type, width, length));
                _ = Add(slide, $"{width}-{length}", PresetShape.Line, 50 + (150 * (int)length), 50 + (50 * (int)width), Fill.None, line, height: 0);
            }
        }

        return slide;
    }

    /// <summary>Heads at both ends of an elbow, on a closed figure, which has none, on a hairline and on a translucent line.</summary>
    private static Slide ArrowPaths(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        var triangle = new LineEnd(LineEndType.Triangle);
        var both = new LineProperties(Length.FromPoints(4), fill: Fill.Solid(Rgb(0)), head: triangle, tail: new LineEnd(LineEndType.Oval));
        _ = Add(slide, "elbow", PresetShape.BentConnector3, 50, 50, Fill.None, both);
        _ = Add(slide, "closed", PresetShape.Rectangle, 200, 50, Fill.None, both);
        _ = Add(slide, "hairline", PresetShape.Line, 350, 50, Fill.None, new LineProperties(Length.Zero, fill: Fill.Solid(Rgb(0)), tail: triangle), height: 0);
        _ = Add(slide, "translucent", PresetShape.Line, 500, 50, Fill.None, both with { Fill = Fill.Solid(Rgb(0).WithAlpha(new Ratio(50_000))) }, height: 0);
        return slide;
    }
}
