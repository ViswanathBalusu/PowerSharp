// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Themes;
using DeclaredStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>Stroke styles, dashes, hairlines and the paints of lines (T24.02.06, FR-SCN-099, FR-SCN-100, FR-SCN-101, FR-SCN-105).</summary>
[TestClass]
public sealed class StrokeStyleMapperTests
{
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);

    /// <summary>The bits that ECMA-376 gives for each value, one per width of the line.</summary>
    public static IEnumerable<(PresetLineDash Dash, string Bits)> Presets =>
    [
        (PresetLineDash.Solid, "1"),
        (PresetLineDash.Dot, "1000"),
        (PresetLineDash.Dash, "1111000"),
        (PresetLineDash.LargeDash, "11111111000"),
        (PresetLineDash.DashDot, "11110001000"),
        (PresetLineDash.LargeDashDot, "111111110001000"),
        (PresetLineDash.LargeDashDotDot, "1111111100010001000"),
        (PresetLineDash.SystemDash, "1110"),
        (PresetLineDash.SystemDot, "10"),
        (PresetLineDash.SystemDashDot, "111010"),
        (PresetLineDash.SystemDashDotDot, "11101010"),
    ];

    /// <summary>
    /// Flat and square caps keep the lengths; PowerPoint draws square caps only at the ends of the line. A round cap of half a width at each end
    /// of a dash lies inside of the length.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Presets))]
    public void Map_PresetDash_ScalesTheBitsByTheWidth(PresetLineDash dash, string bits)
    {
        foreach (double width in (double[])[0.75, 6])
        {
            foreach (LineCap cap in Enum.GetValues<LineCap>())
            {
                StrokeStyle style = StrokeStyleMapper.Map(new LineProperties(Length.FromPoints(width), cap, dash: LineDash.Preset(dash)));

                float[] expected = [.. RunsOf(bits).Select((run, i) => (float)width * (cap == LineCap.Round ? (i % 2 == 0 ? Math.Max(run - 1, 0) : run + 1) : run))];
                AssertDashes(expected, style, (float)width);
                Assert.AreEqual((float)width, style.Width);
                Assert.AreEqual(cap != LineCap.Square, style.CapsOnDashes);
            }
        }
    }

    [TestMethod]
    public void Map_CustomDash_IsInThousandthsOfAPercentOfTheWidth()
    {
        CustomDash dash = LineDash.Custom([new DashStop(new Ratio(300_000), new Ratio(100_000))]);

        AssertDashes([12, 4], StrokeStyleMapper.Map(new LineProperties(Length.FromPoints(4), dash: dash)), 4);
    }

    [TestMethod]
    public void Map_JoinsAndCaps()
    {
        StrokeStyle miter = StrokeStyleMapper.Map(new LineProperties(join: LineJoin.Miter(new Ratio(800_000)), cap: LineCap.Square));
        StrokeStyle miter2 = StrokeStyleMapper.Map(new LineProperties(join: LineJoin.Miter(new Ratio(200_000)), cap: LineCap.Round));
        StrokeStyle bevel = StrokeStyleMapper.Map(new LineProperties(join: LineJoin.Bevel));

        Assert.AreEqual((StrokeJoin.Miter, 8f, StrokeCap.Square), (miter.Join, miter.MiterLimit, miter.Cap));
        Assert.AreEqual((StrokeJoin.Miter, 2f, StrokeCap.Round), (miter2.Join, miter2.MiterLimit, miter2.Cap));
        Assert.AreEqual((StrokeJoin.Bevel, StrokeCap.Flat), (bevel.Join, bevel.Cap));
        Assert.AreEqual(StrokeJoin.Round, StrokeStyleMapper.Map(new LineProperties()).Join);
        Assert.AreEqual(8f, StrokeStyleMapper.Map(new LineProperties(join: LineJoin.Miter())).MiterLimit);
        Assert.AreEqual(1f, StrokeStyleMapper.Map(new LineProperties(join: LineJoin.Miter(new Ratio(20_000)))).MiterLimit);
    }

    [TestMethod]
    public void Line_WidthZero_StaysASolidHairline()
    {
        ScenePage page = Draw(new LineProperties(new Length(0), compound: CompoundLine.Double, alignment: PenAlignment.Inset, fill: Fill.Solid(s_black), dash: LineDash.Preset(PresetLineDash.Dash)));

        StrokeStyle style = page.DisplayList.Resources.Strokes[new StrokeId(0)];
        Assert.IsTrue(style.IsHairline);
        Assert.IsTrue(style.DashArray.IsEmpty);
        Assert.Contains("StrokePath", TestSceneEnvironment.Text(page));
    }

    [TestMethod]
    public void Line_NoFill_IsNotDrawn()
    {
        Assert.DoesNotContain("StrokePath", TestSceneEnvironment.Text(Draw(new LineProperties(Length.FromPoints(3), fill: Fill.None))));
    }

    /// <summary>A box of 100 × 50 with a line of 10 points: PowerPoint runs the gradient over the 110 points from edge to edge of the line.</summary>
    [TestMethod]
    public void Line_Gradient_SpansTheOutsideOfTheLine()
    {
        GradientFill fill = Fill.LinearGradient(default, new DeclaredStop(new Ratio(0), s_black), new DeclaredStop(new Ratio(100_000), ColorSpec.FromSrgb(255, 0, 0)));

        ScenePage page = Draw(new LineProperties(Length.FromPoints(10), fill: fill));

        LinearGradientPaint paint = page.Paints<LinearGradientPaint>().Single();
        GradientScene.AssertPoint(-5, 25, Apply(paint, paint.Start.X, paint.Start.Y), 0.05f);
        GradientScene.AssertPoint(105, 25, Apply(paint, paint.End.X, paint.End.Y), 0.05f);
    }

    [TestMethod]
    [Requirement("RR-THM-002")]
    public void Line_FromTheThemeStyle_KeepsDeclaredPropertiesAndTakesTheRest()
    {
        ScenePage page = Draw(new LineProperties(Length.FromPoints(7)), new ShapeStyleReference { Line = new StyleMatrixReference(1, ColorSpec.FromSrgb(0, 255, 0)) });

        Assert.AreEqual(7f, page.DisplayList.Resources.Strokes[new StrokeId(0)].Width);
        Assert.AreEqual(new ColorF(0, 1, 0, 1), page.Paints<SolidPaint>().Single().Color);
    }

    internal static ScenePage Draw(LineProperties line, ShapeStyleReference? style = null, PresetShape preset = PresetShape.Rectangle)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(new SceneComponents { Fill = TestPart.Nothing, Line = new LineEmitter() }) };
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(20, 30, 100, 50));
        shape.Style = style;
        shape.Format.Line = line;
        ScenePage page = scene.BuildSlide(0);
        scene.Sink.AssertNone();
        return page;
    }

    private static Primitives.Geometry.PointF Apply(LinearGradientPaint paint, float x, float y)
    {
        var point = Vector2.Transform(new Vector2(x, y), paint.Transform);
        return new Primitives.Geometry.PointF(point.X, point.Y);
    }

    private static int[] RunsOf(string bits)
    {
        var runs = new List<int>();
        for (int i = 0; i < bits.Length; i++)
        {
            if (i == 0 || bits[i] != bits[i - 1])
            {
                runs.Add(0);
            }

            runs[^1]++;
        }

        return runs.Count == 1 ? [] : [.. runs];
    }

    /// <summary>A dash of no length has a thousandth of the width, because a stroke style takes no zero.</summary>
    private static void AssertDashes(float[] expected, StrokeStyle style, float width)
    {
        Assert.AreEqual(expected.Length, style.DashArray.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], style.DashArray[i], width / 1000);
        }
    }
}
