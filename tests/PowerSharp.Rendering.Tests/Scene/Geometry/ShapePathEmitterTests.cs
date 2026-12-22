// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Geometry;

/// <summary>The paths of shapes and their fill modes (T24.02.02, FR-SCN-091, FR-SCN-092).</summary>
[TestClass]
public sealed class ShapePathEmitterTests
{
    private static readonly SceneComponents s_components = new()
    {
        Fill = new TestPart(static element =>
        {
            using BuilderScope transform = element.Builder.Transform(element.Transform);
            ShapePathEmitter.Fill(element.Builder, element.Outline, static mode => new SolidPaint(PathFillModeColors.Apply(new ColorF(0.5f, 0.25f, 1, 0.5f), mode)));
        }),
        Text = TestPart.Nothing,
        Line = new TestPart(static element =>
        {
            using BuilderScope transform = element.Builder.Transform(element.Transform);
            ShapePathEmitter.Stroke(element.Builder, element.Outline, element.Builder.AddStroke(new StrokeStyle(1)), element.Builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
        }),
    };

    [TestMethod]
    [DataRow(PresetShape.Can)]
    [DataRow(PresetShape.Cube)]
    [DataRow(PresetShape.Donut)]
    [DataRow(PresetShape.SmileyFace)]
    public void Preset_DrawsItsPaths(PresetShape preset)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(s_components) };
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(10, 20, 100, 80));

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), preset.ToString());
        scene.Sink.AssertCodes();
    }

    [TestMethod]
    public void CustomGeometry_SuppressesTheFillAndTheLineOfItsPaths()
    {
        CustomGeometryBuilder geometry = CustomGeometry.CreateBuilder();
        Triangle(geometry.BeginPath(Points(100), Points(100), stroke: false), 0);
        Triangle(geometry.BeginPath(Points(100), Points(100), PathFillMode.None), 50);
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(s_components) };
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "custom");
        shape.Geometry = geometry.Build();

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(1, page.DisplayList.Commands.ToArray().Count(command => command.Opcode == Opcode.FillPath));
        Assert.AreEqual(1, page.DisplayList.Commands.ToArray().Count(command => command.Opcode == Opcode.StrokePath));
        TestSceneEnvironment.AssertSnapshot(page, "CustomGeometry");
    }

    [TestMethod]
    public void Fill_NullPaint_DrawsNothingAndAsksOnceForEachMode()
    {
        var asked = new List<PathFillMode>();
        var builder = new DisplayListBuilder(new SizeF(100, 100));
        var outline = ShapeOutline.Of(PresetGeometry.Create(PresetShape.SmileyFace), new SizeF(100, 80));

        ShapePathEmitter.Fill(builder, outline, mode =>
        {
            asked.Add(mode);
            return null;
        });

        Assert.AreEqual(0, builder.Build().Commands.ToArray().Length);
        CollectionAssert.AllItemsAreUnique(asked);
        CollectionAssert.DoesNotContain(asked, PathFillMode.None);
    }

    /// <summary>The bytes that PowerPoint draws; every value is reproduced exactly.</summary>
    [TestMethod]
    [DataRow(0x808080, 0x4D4D4D, 0x676767, 0xB3B3B3, 0x999999)]
    [DataRow(0x4472C4, 0x294476, 0x375C9E, 0x8FAADC, 0x698ED0)]
    [DataRow(0xC00000, 0x730000, 0x9A0000, 0xD96666, 0xCC3232)]
    [DataRow(0xFFC000, 0x997300, 0xCD9A00, 0xFFD966, 0xFFCC32)]
    [DataRow(0x202020, 0x131313, 0x1A1A1A, 0x797979, 0x4C4C4C)]
    public void Modes_MatchPowerPoint(int color, int darken, int darkenLess, int lighten, int lightenLess)
    {
        ColorF source = Color(color) with { A = 0.25f };

        AssertColor(color, PathFillModeColors.Apply(source, PathFillMode.Normal));
        AssertColor(darken, PathFillModeColors.Apply(source, PathFillMode.Darken));
        AssertColor(darkenLess, PathFillModeColors.Apply(source, PathFillMode.DarkenLess));
        AssertColor(lighten, PathFillModeColors.Apply(source, PathFillMode.Lighten));
        AssertColor(lightenLess, PathFillModeColors.Apply(source, PathFillMode.LightenLess));
    }

    private static ColorF Color(int rgb)
    {
        return new ColorF((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
    }

    private static void AssertColor(int expected, ColorF actual)
    {
        const float Step = 0.51f / 255;
        ColorF color = Color(expected);
        Assert.AreEqual(color.R, actual.R, Step);
        Assert.AreEqual(color.G, actual.G, Step);
        Assert.AreEqual(color.B, actual.B, Step);
        Assert.AreEqual(0.25f, actual.A);
    }

    private static void Triangle(CustomGeometryBuilder geometry, double x)
    {
        _ = geometry.MoveTo(Points(x), default).LineTo(Points(x + 50), default).LineTo(Points(x), Points(100)).Close().EndPath();
    }

    private static Length Points(double points)
    {
        return Length.FromPoints(points);
    }
}