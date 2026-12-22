// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using GradientStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Scene.Paints;

/// <summary>Pattern fills, group fills and the fill part (T24.02.05, FR-SCN-071, FR-SCN-096 to FR-SCN-098).</summary>
[TestClass]
public sealed class FillEmitterTests
{
    private static readonly Fill s_gradient = Fill.LinearGradient(default, new GradientStop(default, ColorSpec.FromSrgb(255, 0, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(0, 0, 255)));

    [TestMethod]
    [DataRow(PresetPattern.Percent50, "Pct50")]
    [DataRow(PresetPattern.DarkDownwardDiagonal, "DkDnDiag")]
    [DataRow(PresetPattern.ZigZag, "ZigZag")]
    public void Pattern_WithThemeColors_MatchesTheSnapshot(PresetPattern pattern, string name)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddBox(scene, Fill.Pattern(pattern, ColorSpec.FromScheme(SchemeColor.Accent1), ColorSpec.FromScheme(SchemeColor.Background2)));

        ScenePage page = scene.BuildSlide(0);

        TestSceneEnvironment.AssertSnapshot(page, name);
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void EveryPreset_HasCells()
    {
        PresetPattern[] presets = [.. Enum.GetValues<PresetPattern>().Where(static preset => preset != PresetPattern.Unknown)];

        Assert.HasCount(54, presets);
        foreach (PresetPattern preset in presets)
        {
            PresetPatternMask? mask = PresetPatternMask.Of(preset);
            Assert.IsNotNull(mask, preset.ToString());
            Assert.IsTrue(mask.Value.Foreground is not (0 or ulong.MaxValue), preset.ToString());
            Assert.AreEqual(0UL, mask.Value.Foreground & mask.Value.Edge, preset.ToString());
        }
    }

    /// <summary>The share of the foreground in the cells is the percentage of the name, as far as 64 cells can show it.</summary>
    [TestMethod]
    [DataRow(PresetPattern.Percent5, 2)]
    [DataRow(PresetPattern.Percent10, 4)]
    [DataRow(PresetPattern.Percent20, 8)]
    [DataRow(PresetPattern.Percent25, 16)]
    [DataRow(PresetPattern.Percent50, 32)]
    [DataRow(PresetPattern.Percent75, 56)]
    [DataRow(PresetPattern.Percent90, 62)]
    public void PercentPreset_HasTheMeasuredNumberOfCells(PresetPattern preset, int cells)
    {
        Assert.AreEqual(cells, BitOperations.PopCount(PresetPatternMask.Of(preset)!.Value.Foreground));
    }

    /// <summary>A turned shape does not turn its pattern: the paint leads from the page into the space of the shape.</summary>
    [TestMethod]
    public void Pattern_StaysOnThePage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddBox(scene, Fill.Pattern(PresetPattern.Cross, ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromSrgb(255, 255, 255)));
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(30) };

        ScenePage page = scene.BuildSlide(0);

        PatternPaint paint = page.Paints<PatternPaint>().Single();
        Matrix3x2 shapeToPage = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out _);
        GradientScene.AssertMatrix(Matrix3x2.Identity, paint.Transform * shapeToPage);
        Assert.AreEqual(new RectangleF(0, 0, 6, 6), paint.TileRect);
    }

    /// <summary>Two shapes and a line with the same pattern share a tile; without colors a pattern is black on white.</summary>
    [TestMethod]
    public void Tile_IsSharedOnAPage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var pattern = new PatternFill(PresetPattern.Plaid, null, null);
        _ = AddBox(scene, pattern);
        AddBox(scene, pattern).Format.Line = new LineProperties(Length.FromPoints(5), fill: pattern);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(1, page.DisplayList.Resources.SubLists.Count);
        CollectionAssert.AreEquivalent(
            new List<ColorF> { new(0, 0, 0, 1), new(1, 1, 1, 1) },
            page.Paints<SolidPaint>().Select(static paint => paint.Color).ToList());
        Assert.HasCount(1, page.Commands(Opcode.StrokePath));
    }

    [TestMethod]
    public void UnknownPattern_IsItsBackgroundColor()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddBox(scene, new PatternFill(PresetPattern.Unknown, ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromSrgb(255, 0, 0), "stripes"));

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(new ColorF(1, 0, 0, 1), page.Paints<SolidPaint>().Single().Color);
        Assert.IsEmpty(page.Paints<PatternPaint>());
    }

    /// <summary>
    /// The group spans x from 100 to 300. Its gradient must have the same ends on the page for both children, also for the one that is turned, and
    /// for one in a group without a fill of its own kind.
    /// </summary>
    [TestMethod]
    public void GroupFill_IsOneGradientAcrossTheChildren()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape[] children = [AddBox(scene, Fill.Group, 100), AddBox(scene, Fill.Group, 200)];
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group(children);
        group.Format.Fill = s_gradient;
        children[1].Transform = children[1].Transform! with { Rotation = Angle.FromDegrees(180) };

        ScenePage page = scene.BuildSlide(0);

        LinearGradientPaint[] paints = page.Paints<LinearGradientPaint>();
        Assert.HasCount(2, paints);
        for (int i = 0; i < 2; i++)
        {
            Matrix3x2 toPage = paints[i].Transform * SlideSpaceTransforms.Instance.GetShapeTransform(children[i], out _);
            Assert.AreEqual(100, Vector2.Transform(new Vector2(paints[i].Start.X, paints[i].Start.Y), toPage).X, 0.01f);
            Assert.AreEqual(300, Vector2.Transform(new Vector2(paints[i].End.X, paints[i].End.Y), toPage).X, 0.01f);
        }

        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void GroupFill_OfANestedGroup_ComesFromTheNearestGroupWithAFill()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeTree shapes = scene.Presentation.Slides[0].Shapes;
        GroupShape inner = shapes.Group([AddBox(scene, Fill.Group), AddBox(scene, Fill.Group, 200)]);
        inner.Format.Fill = Fill.Group;
        GroupShape outer = shapes.Group([inner, AddBox(scene, Fill.None, 300)]);
        outer.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0, 255, 0));

        ScenePage page = scene.BuildSlide(0);

        Assert.HasCount(2, page.Commands(Opcode.FillPath));
        Assert.AreEqual(new ColorF(0, 1, 0, 1), page.Paints<SolidPaint>().Single().Color);
    }

    [TestMethod]
    public void GroupFill_WithoutAFilledGroup_DrawsNothing()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddBox(scene, Fill.Group);

        Assert.IsEmpty(scene.BuildSlide(0).Commands(Opcode.FillPath));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void SlideBackground_WithAGradient_CoversThePageInsideAnArtifact()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.Slides[0].Background.Properties = new BackgroundProperties(s_gradient);

        ScenePage page = scene.BuildSlide(0);

        Opcode[] order = [.. page.DisplayList.Commands.ToArray().Select(static command => command.Opcode)];
        CollectionAssert.AreEqual(new[] { Opcode.BeginArtifact, Opcode.FillPath, Opcode.EndArtifact }, order[..3]);
        PathId path = page.Commands(Opcode.FillPath)[0].AsFillPath().Path;
        Assert.AreEqual(new RectangleF(0, 0, 960, 540), page.DisplayList.Resources.Paths[path].Bounds);
        LinearGradientPaint paint = page.Paints<LinearGradientPaint>().Single();
        Assert.AreEqual(960, paint.End.X - paint.Start.X, 0.01f);
    }

    /// <summary>A shape with <c>useBgFill</c> shows the background where it lies: the gradient still spans the page.</summary>
    [TestMethod]
    public void BackgroundFill_OfAShape_SpansThePage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.Slides[0].Background.Properties = new BackgroundProperties(s_gradient);
        AutoShape shape = AddBox(scene, Fill.None);
        shape.UseBackgroundFill = true;

        ScenePage page = scene.BuildSlide(0);

        LinearGradientPaint paint = page.Paints<LinearGradientPaint>()[^1];
        Matrix3x2 toPage = paint.Transform * SlideSpaceTransforms.Instance.GetShapeTransform(shape, out _);
        Assert.HasCount(2, page.Commands(Opcode.FillPath));
        Assert.AreEqual(0, Vector2.Transform(new Vector2(paint.Start.X, paint.Start.Y), toPage).X, 0.01f);
        Assert.AreEqual(960, Vector2.Transform(new Vector2(paint.End.X, paint.End.Y), toPage).X, 0.01f);
    }

    [TestMethod]
    public void PictureFill_IsDelegated()
    {
        var pictures = new RecordingPictures();
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(SceneComponents.Default with { PictureFill = pictures }) };
        var fill = new PictureFill(new Blip());
        _ = AddBox(scene, fill);

        _ = scene.BuildSlide(0);

        Assert.AreSame(fill, pictures.Areas.Single().Fill);
        scene.Sink.AssertNone();
    }

    private static AutoShape AddBox(TestSceneEnvironment scene, Fill fill, double x = 100)
    {
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "Box", x, 60);
        shape.Format.Fill = fill;
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    private sealed class RecordingPictures : IPictureFillEmitter
    {
        public List<FillArea> Areas { get; } = [];

        public void Fill(PageBuildState page, PictureFill fill, FillArea area)
        {
            Areas.Add(area);
        }
    }
}
