// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Geometry;

/// <summary>What shapes become in the display list (T09.19.01, T09.19.03, T09.19.07, RR-SHP-001, RR-SHP-007, RR-SHP-014, RR-SHP-015).</summary>
[TestClass]
public sealed class PresetGeometrySnapshotTests
{
    /// <summary>Gets every preset.</summary>
    public static IEnumerable<PresetShape> Presets => Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown);

    [TestMethod]
    public void ThereAre187Presets()
    {
        Assert.HasCount(187, Presets.ToArray());
    }

    /// <summary>A shape of 120 × 80 with a fill and a line of 2 points, as slides draw it.</summary>
    [TestMethod]
    [DynamicData(nameof(Presets))]
    public void Preset_MatchesItsSnapshot(PresetShape preset)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(10, 20, 120, 80));
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(128, 128, 128));
        shape.Format.Line = new LineProperties(Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));

        SceneSnapshot.Assert(scene.BuildSlide(0), $"presets/{preset}", scene.Sink.Codes);
    }

    /// <summary>A connector uses the conversion of auto shapes.</summary>
    [TestMethod]
    public void Connector_HasThePathOfTheLinePreset()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        var line = new LineProperties(Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));
        scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Line, TestSceneEnvironment.Box(10, 20, 120, 80)).Format.Line = line;
        scene.Presentation.Slides[1].Shapes.Shapes.AddConnector(
            ConnectorRouting.Straight,
            ConnectorEndpoint.At(Point(10, 20)),
            ConnectorEndpoint.At(Point(130, 100))).Format.Line = line;

        Assert.AreEqual(Drawing(scene.BuildSlide(0)), Drawing(scene.BuildSlide(1)));

        static string Drawing(ScenePage page)
        {
            string text = TestSceneEnvironment.Text(page);
            return text[text.IndexOf("PushTransform", StringComparison.Ordinal)..];
        }

        static Point2D Point(double x, double y)
        {
            return new Point2D(Length.FromPoints(x), Length.FromPoints(y));
        }
    }

    /// <summary>A shape without a width or a height has a line and no fill.</summary>
    [TestMethod]
    [DataRow(PresetShape.Rectangle, 100, 0, true)]
    [DataRow(PresetShape.Rectangle, 0, 100, true)]
    [DataRow(PresetShape.Line, 100, 0, true)]
    [DataRow(PresetShape.Ellipse, 100, 0, true)]
    [DataRow(PresetShape.Rectangle, 100, 50, false)]
    public void ZeroSize_IsOnlyALine(PresetShape preset, double width, double height, bool isFlat)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(10, 20, width, height));
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(128, 128, 128));
        shape.Format.Line = new LineProperties(Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));

        Opcode[] drawing = [.. scene.BuildSlide(0).DisplayList.Commands.ToArray().Select(static command => command.Opcode).Where(static code => code is Opcode.FillPath or Opcode.StrokePath)];

        CollectionAssert.AreEqual(isFlat ? [Opcode.StrokePath] : new[] { Opcode.FillPath, Opcode.StrokePath }, drawing);
        scene.Sink.AssertNone();
    }

    /// <summary>A hundred equal shapes share the resource of their path.</summary>
    [TestMethod]
    public void EqualShapes_ShareOnePath()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        for (int i = 0; i < 100; i++)
        {
            AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Heart, TestSceneEnvironment.Box(i, i, 120, 80));
            shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(128, 128, 128));
            shape.Format.Line = new LineProperties(fill: Fill.None);
        }

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(100, page.DisplayList.Commands.ToArray().Count(static command => command.Opcode == Opcode.FillPath));
        Assert.AreEqual(1, page.DisplayList.Resources.Paths.Count);
    }
}
