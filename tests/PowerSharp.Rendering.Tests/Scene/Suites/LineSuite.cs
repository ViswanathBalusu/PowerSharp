// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>
/// The lines of shapes (T24.25.04, TR-SCN-006, spec 24 section 6.5): snapshots, and next to them the lengths that the specification gives. The snapshots of the preset
/// dashes, the compound types, the joins and the paints of lines belong to <see cref="Strokes.LineSnapshotTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-006")]
public sealed class LineSuite
{
    private const double Tolerance = 0.001;

    // A stroke style accepts no dash of 0, so a dot is 1/1024 of the width long.
    private const float Dot = 1 / 256f;

    /// <summary>Gets the dashes and gaps of <c>ST_PresetLineDashVal</c> in widths of the line.</summary>
    public static IEnumerable<object[]> Dashes =>
        from preset in new (PresetLineDash Dash, float[] Pattern)[]
        {
            (PresetLineDash.Solid, []),
            (PresetLineDash.Dot, [1, 3]),
            (PresetLineDash.Dash, [4, 3]),
            (PresetLineDash.LargeDash, [8, 3]),
            (PresetLineDash.DashDot, [4, 3, 1, 3]),
            (PresetLineDash.LargeDashDot, [8, 3, 1, 3]),
            (PresetLineDash.LargeDashDotDot, [8, 3, 1, 3, 1, 3]),
            (PresetLineDash.SystemDash, [3, 1]),
            (PresetLineDash.SystemDot, [1, 1]),
            (PresetLineDash.SystemDashDot, [3, 1, 1, 1]),
            (PresetLineDash.SystemDashDotDot, [3, 1, 1, 1, 1, 1]),
        }
        from cap in Enum.GetValues<LineCap>()
        select new object[] { preset.Dash, cap, preset.Pattern };

    public static IEnumerable<object[]> Arrowheads =>
        from type in FillLineFixtures.Heads
        from width in Enum.GetValues<LineEndSize>()
        from length in Enum.GetValues<LineEndSize>()
        select new object[] { type, width, length };

    [TestMethod]
    [Requirement("TR-SCN-001")]
    public void Group_MatchesItsSnapshots()
    {
        SuiteRunner.Run("lines");
    }

    [TestMethod]
    public void Dashes_HasEveryPreset()
    {
        CollectionAssert.AreEquivalent(
            Enum.GetValues<PresetLineDash>().Where(static dash => dash != PresetLineDash.Unknown).ToArray(),
            Dashes.Select(static row => (PresetLineDash)row[0]).Distinct().ToArray());
    }

    /// <summary>A round cap takes one width from the dash and gives it to the gap; square caps lie only at the ends of the line.</summary>
    [TestMethod]
    [Requirement("FR-SCN-100")]
    [DynamicData(nameof(Dashes))]
    public void PresetDash_IsAMultipleOfTheWidth(PresetLineDash preset, LineCap cap, float[] pattern)
    {
        using SuitePage page = Draw(PresetShape.Line, new LineProperties(Length.FromPoints(4), cap, fill: Black, dash: LineDash.Preset(preset)));

        StrokeStyle stroke = page.Drawn.Single().Stroke!;

        int round = cap == LineCap.Round ? 1 : 0;
        AssertDashes([.. pattern.Select((length, i) => 4 * (i % 2 == 0 ? length - round : length + round))], stroke);
        Assert.AreEqual(4f, stroke.Width);
        Assert.AreEqual(cap switch { LineCap.Round => StrokeCap.Round, LineCap.Square => StrokeCap.Square, _ => StrokeCap.Flat }, stroke.Cap);
        if (preset != PresetLineDash.Solid)
        {
            Assert.AreEqual(cap != LineCap.Square, stroke.CapsOnDashes);
        }
    }

    /// <summary>Dashes of 3 and 0.5 widths of 4 points with gaps of 1 and 2; with round caps the short one is a dot. Those of the rectangle start at its last corner.</summary>
    [TestMethod]
    [Requirement("FR-SCN-100")]
    [DataRow(LineCap.Flat, new[] { 12f, 4, 2, 8 }, 0f)]
    [DataRow(LineCap.Square, new[] { 12f, 4, 2, 8 }, 0f)]
    [DataRow(LineCap.Round, new[] { 8f, 8, 0, 12 }, 24f)]
    public void CustomDash_IsAMultipleOfTheWidth(LineCap cap, float[] pattern, float offset)
    {
        using SuitePage page = SuiteRunner.Open("lines", "dash-custom");

        DrawnCommand line = page.Of("line" + cap).Single();
        DrawnCommand box = page.Of("box" + cap).Single();
        AssertDashes(pattern, line.Stroke!);
        AssertDashes(pattern, box.Stroke!);
        Assert.AreEqual(0f, line.Stroke!.DashOffset);
        Assert.AreEqual(offset, box.Stroke!.DashOffset, Dot);
        AssertPoint(200, 100 + (100 * (cap switch { LineCap.Flat => 0, LineCap.Square => 1, _ => 2 })), box.Points[0]);
    }

    /// <summary>The bands of a level line of 9 points from the left to the right, whose left side is the upper one, centered and moved to the right side.</summary>
    [TestMethod]
    [Requirement("FR-SCN-102")]
    [Requirement("FR-SCN-103")]
    [DataRow(CompoundLine.Double, new[] { -4.5, -1.5, 1.5, 4.5 })]
    [DataRow(CompoundLine.ThickThin, new[] { -4.5, 0.9, 2.7, 4.5 })]
    [DataRow(CompoundLine.ThinThick, new[] { -4.5, -2.7, -0.9, 4.5 })]
    [DataRow(CompoundLine.Triple, new[] { -4.5, -3, -1.5, 1.5, 3, 4.5 })]
    public void CompoundLine_IsItsBands(CompoundLine compound, double[] edges)
    {
        foreach (PenAlignment alignment in Enum.GetValues<PenAlignment>())
        {
            using SuitePage page = Draw(PresetShape.Line, new LineProperties(Length.FromPoints(9), compound: compound, alignment: alignment, fill: Black));

            double[] actual = [.. page.Drawn.SelectMany(static band => new double[] { band.Bounds.Top, band.Bounds.Bottom })];

            Assert.IsTrue(page.Drawn.All(static band => band.Opcode == Opcode.FillPath && band.Bounds is { Left: 50, Right: 150 }));
            Assert.HasCount(edges.Length, actual);
            for (int i = 0; i < edges.Length; i++)
            {
                Assert.AreEqual(50 + edges[i] + (alignment == PenAlignment.Inset ? 4.5 : 0), actual[i], Tolerance, $"{alignment} {i}");
            }
        }
    }

    /// <summary>A line of 6 points is drawn at 12 inside of a rectangle; an open line moves by 3 to the right side of its direction.</summary>
    [TestMethod]
    [Requirement("FR-SCN-103")]
    public void InsetLine_LiesInsideOrOnTheRight()
    {
        using SuitePage page = SuiteRunner.Open("lines", "inset");

        DrawnCommand box = page.Of("box").Single();
        Assert.AreEqual(12f, box.Stroke!.Width);
        AssertBox(50, 50, 150, 100, box.Bounds);
        AssertBox(50, 50, 150, 100, box.Clips.Single());

        // The moved lines are drawn as the areas that they cover.
        DrawnCommand right = page.Of("toTheRight").Single();
        Assert.AreEqual(Opcode.FillPath, right.Opcode);
        AssertBox(200, 50, 300, 56, right.Bounds);
        DrawnCommand left = page.Of("toTheLeft").Single();
        AssertBox(350, 44, 450, 50, left.Bounds);
    }

    /// <summary>
    /// The sizes of section 6.5.3 for a line of 4 points: heads of 2, 3 and 5 widths, a line that ends 2 points inside of a triangle, at the notch of a stealth head,
    /// at the middle of diamonds and ovals, and where the arms of an open head meet.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-104")]
    [DynamicData(nameof(Arrowheads))]
    public void Arrowhead_HasItsSizeAndShortensTheLine(LineEndType type, LineEndSize width, LineEndSize length)
    {
        using SuitePage page = SuiteRunner.Open("lines", "arrow-" + type);
        DrawnCommand[] drawn = page.Of($"{width}-{length}");
        DrawnCommand line = drawn.Single(static command => command.Opcode == Opcode.StrokePath && command.Points.Length == 2);
        DrawnCommand head = drawn.Single(command => !ReferenceEquals(command, line));
        double tip = 150 + (150 * (int)length);
        double axis = 50 + (50 * (int)width);
        double along = new[] { 8.0, 12, 20 }[(int)length];
        double across = new[] { 8.0, 12, 20 }[(int)width];

        Assert.AreEqual(type == LineEndType.Arrow ? Opcode.StrokePath : Opcode.FillPath, head.Opcode);
        double end;
        switch (type)
        {
            case LineEndType.Triangle:
                end = tip - along + 2;
                AssertBox(tip - along, axis - (across / 2), tip, axis + (across / 2), head.Bounds);
                break;
            case LineEndType.Stealth:
                end = tip - (4 * ((int)length + 1));
                AssertBox(tip - along, axis - (across / 2), tip, axis + (across / 2), head.Bounds);
                break;
            case LineEndType.Arrow:
                double back = 4 * new[] { 2, 3, 4.5 }[(int)length];
                double side = 4 * new[] { 1.25, 1.75, 2.5 }[(int)width];
                end = tip - (2 / Math.Sin(Math.Atan2(side, back)));
                AssertBox(end - back, axis - side, end, axis + side, head.Bounds);
                Assert.AreEqual((4f, StrokeCap.Round, StrokeJoin.Miter), (head.Stroke!.Width, head.Stroke.Cap, head.Stroke.Join));
                break;
            default:
                end = tip;
                AssertBox(tip - (along / 2), axis - (across / 2), tip + (along / 2), axis + (across / 2), head.Bounds);
                break;
        }

        AssertPoint(tip - 100, axis, line.Points[0]);
        AssertPoint(end, axis, line.Points[1]);
    }

    [TestMethod]
    [Requirement("FR-SCN-104")]
    [Requirement("FR-SCN-106")]
    public void ArrowPaths_HaveTheirHeadsAtTheEndsOfOpenPaths()
    {
        using SuitePage page = SuiteRunner.Open("lines", "arrow-paths");

        // The elbow goes from (50, 50) over the middle to (150, 100); a medium triangle is 12 points long.
        DrawnCommand[] elbow = page.Of("elbow");
        DrawnCommand line = elbow.Single(static command => command.Opcode == Opcode.StrokePath);
        DrawnCommand[] heads = [.. elbow.Where(static command => command.Opcode == Opcode.FillPath)];
        Assert.HasCount(2, heads);
        AssertBox(50, 44, 62, 56, heads[0].Bounds);
        AssertBox(144, 94, 156, 106, heads[1].Bounds);
        AssertPoint(60, 50, line.Points[0]);
        AssertPoint(150, 100, line.Points[^1]);

        Assert.AreEqual(Opcode.StrokePath, page.Of("closed").Single().Opcode);

        // The head of a hairline is that of a line of 2 points.
        DrawnCommand[] hairline = page.Of("hairline");
        Assert.IsTrue(hairline.Single(static command => command.Opcode == Opcode.StrokePath).Stroke!.IsHairline);
        AssertBox(444, 47, 450, 53, hairline.Single(static command => command.Opcode == Opcode.FillPath).Bounds);
        AssertPoint(445, 50, hairline.Single(static command => command.Opcode == Opcode.StrokePath).Points[1]);

        // A translucent line and its heads are one layer.
        Assert.IsTrue(page.Of("translucent").All(static command => command.Paint is SolidPaint { Color.A: 1 }));
        Assert.AreEqual(0.5f, page.Page.Commands(Opcode.PushLayer).Single().AsPushLayer(page.Page.DisplayList.Payloads).Parameters.Opacity, 1e-4f);
    }

    private static Fill Black => Fill.Solid(SceneDeckFactory.Rgb(0));

    /// <summary>Draws one shape of 100 points with a line at (50, 50).</summary>
    private static SuitePage Draw(PresetShape preset, LineProperties line)
    {
        return new SuitePage(new SceneFixture(nameof(Draw), scene =>
        {
            Slide slide = scene.AddSlide();
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(50, 50, 100, 0));
            shape.Format.Fill = Fill.None;
            shape.Format.Line = line;
            return slide;
        }));
    }

    private static void AssertDashes(float[] expected, StrokeStyle stroke)
    {
        float[] actual = stroke.DashArray.ToArray();
        Assert.HasCount(expected.Length, actual);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], expected[i] == 0 ? Dot : 0, string.Join(' ', actual));
        }
    }

    private static void AssertBox(double left, double top, double right, double bottom, RectangleF box)
    {
        AssertPoint(left, top, new Vector2(box.Left, box.Top));
        AssertPoint(right, bottom, new Vector2(box.Right, box.Bottom));
    }

    private static void AssertPoint(double x, double y, Vector2 point)
    {
        Assert.AreEqual(x, point.X, Tolerance, $"{point}");
        Assert.AreEqual(y, point.Y, Tolerance, $"{point}");
    }
}
