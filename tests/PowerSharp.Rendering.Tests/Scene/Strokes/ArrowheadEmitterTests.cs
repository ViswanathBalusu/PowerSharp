// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>
/// Arrowheads (T24.02.08, FR-SCN-104, FR-SCN-106). The expected sizes are those of pictures and dash patterns of PowerPoint 16.0 build
/// 20625, in multiples of the line width: 2, 3 and 5 for the filled heads.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-104")]
public sealed class ArrowheadEmitterTests
{
    private const float Width = 4;
    private static readonly Fill s_black = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0));
    private static readonly Path s_line = Polyline((0, 0), (200, 0));

    public static IEnumerable<object[]> Ends =>
        from type in new[] { LineEndType.Triangle, LineEndType.Stealth, LineEndType.Diamond, LineEndType.Oval, LineEndType.Arrow }
        from width in Enum.GetValues<LineEndSize>()
        from length in Enum.GetValues<LineEndSize>()
        select new object[] { type, width, length };

    [TestMethod]
    [DynamicData(nameof(Ends))]
    public void StraightLine_HasTheHeadAtItsEndAndIsShorter(LineEndType type, LineEndSize width, LineEndSize length)
    {
        float[] sizes = [2 * Width, 3 * Width, 5 * Width];
        float along = sizes[(int)length];
        float across = sizes[(int)width];

        ArrowheadShape shape = ArrowheadShape.Of(new LineEnd(type, width, length), Width)!.Value;
        (Path line, List<ArrowheadPlacement> heads, _) = Shorten(s_line, shape, null);

        RectangleF head = ArrowheadEmitter.GetPath(shape, heads.Single()).Bounds;
        Assert.AreEqual(new ArrowheadPlacement(Vector2.Zero, Vector2.UnitX), heads.Single());
        Assert.AreEqual(200f, line.Bounds.Right);
        switch (type)
        {
            case LineEndType.Triangle:
                AssertBox(head, 0, along, across);
                Assert.AreEqual(along - (Width / 2), line.Bounds.Left, 1e-3f);
                break;
            case LineEndType.Stealth:
                AssertBox(head, 0, along, across);
                Assert.AreEqual(((int)length + 1) * Width, line.Bounds.Left, 1e-3f);
                break;
            case LineEndType.Arrow:
                // The center lines start where their miter ends at the tip, and the line starts there too.
                double half = new[] { 1.25, 1.75, 2.5 }[(int)width] * Width;
                double run = new[] { 2.0, 3.0, 4.5 }[(int)length] * Width;
                double apex = Width / 2 / Math.Sin(Math.Atan(half / run));
                AssertBox(head, (float)apex, (float)(apex + run), (float)(2 * half));
                Assert.AreEqual(apex, line.Bounds.Left, 1e-3);
                break;
            default:
                AssertBox(head, -along / 2, along / 2, across);
                Assert.AreEqual(0f, line.Bounds.Left);
                break;
        }
    }

    /// <summary>PowerPoint draws the heads of every line of up to two points with one size.</summary>
    [TestMethod]
    [DataRow(0f, 6f)]
    [DataRow(0.5f, 6f)]
    [DataRow(2f, 6f)]
    [DataRow(3f, 9f)]
    public void ThinLines_HaveHeadsOfALineOfTwoPoints(float width, float expected)
    {
        ArrowheadShape shape = ArrowheadShape.Of(new LineEnd(LineEndType.Triangle), width)!.Value;

        Assert.AreEqual((expected, expected / 2), (shape.Length, shape.HalfWidth));
    }

    /// <summary>The path goes 14.4 points down and then right; PowerPoint turns the head to where the path is as far away as the head is long.</summary>
    [TestMethod]
    [DataRow(LineEndType.Triangle, LineEndSize.Small, 0f, 1f)]
    [DataRow(LineEndType.Triangle, LineEndSize.Large, 0.6939776f, 0.72f)]
    [DataRow(LineEndType.Stealth, LineEndSize.Large, 0f, 1f)]
    public void Axis_RunsThroughThePathAtTheReachOfTheHead(LineEndType type, LineEndSize size, float x, float y)
    {
        ArrowheadShape shape = ArrowheadShape.Of(new LineEnd(type, size, size), Width)!.Value;

        (Path line, List<ArrowheadPlacement> heads, _) = Shorten(Polyline((0, 0), (0, 14.4f), (100, 14.4f)), shape, null);

        Vector2 axis = heads.Single().Axis;
        Assert.AreEqual(x, axis.X, 1e-3f);
        Assert.AreEqual(y, axis.Y, 1e-3f);
        AssertPoint(axis * shape.Shortening, line.Points[0]);
    }

    [TestMethod]
    public void ShortLine_KeepsTheHeadsAndLosesItself()
    {
        ArrowheadShape shape = ArrowheadShape.Of(new LineEnd(LineEndType.Triangle), Width)!.Value;

        (Path line, List<ArrowheadPlacement> heads, List<ArrowheadPlacement> tails) = Shorten(Polyline((0, 0), (8, 0)), shape, shape);

        Assert.IsTrue(line.IsEmpty);
        Assert.AreEqual(new ArrowheadPlacement(Vector2.Zero, Vector2.UnitX), heads.Single());
        Assert.AreEqual(new ArrowheadPlacement(new Vector2(8, 0), -Vector2.UnitX), tails.Single());
    }

    [TestMethod]
    public void ClosedRectangle_HasNoHead()
    {
        ScenePage page = StrokeStyleMapperTests.Draw(new LineProperties(Length.FromPoints(4), fill: s_black, head: new LineEnd(LineEndType.Triangle)));

        Assert.AreEqual(1, page.Commands(Opcode.StrokePath).Length);
        Assert.AreEqual(0, page.Commands(Opcode.FillPath).Length);
    }

    /// <summary>The box is 100 by 50: the connector leaves its left and right sides horizontally, and the heads turn a little into the curve.</summary>
    [TestMethod]
    [Requirement("FR-SCN-106")]
    public void CurvedConnector_HasBothEnds()
    {
        ScenePage page = StrokeStyleMapperTests.Draw(
            new LineProperties(Length.FromPoints(2), fill: s_black, head: new LineEnd(LineEndType.Triangle), tail: new LineEnd(LineEndType.Stealth)),
            preset: PresetShape.CurvedConnector3);

        Path[] fills = [.. page.Commands(Opcode.FillPath).Select(command => page.DisplayList.Resources.Paths[command.AsFillPath().Path])];
        Path line = page.DisplayList.Resources.Paths[page.Commands(Opcode.StrokePath).Single().AsStrokePath().Path];
        Assert.HasCount(2, fills);
        AssertPoint(new Vector2(0, 0), fills[0].Points[0]);
        AssertPoint(new Vector2(100, 50), fills[1].Points[0]);
        Assert.IsTrue(line.Points[0] is { X: > 4.8f and < 5, Y: > 0 and < 1 }, $"{line.Points[0]}");
        Assert.IsTrue(line.Points[^1] is { X: > 96 and < 96.2f, Y: < 50 and > 49 }, $"{line.Points[^1]}");
    }

    /// <summary>As in PowerPoint, the line and its heads do not darken where they overlap.</summary>
    [TestMethod]
    public void TranslucentLine_IsOneArea()
    {
        Fill half = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0).WithAlpha(new Ratio(50_000)));

        ScenePage page = StrokeStyleMapperTests.Draw(new LineProperties(Length.FromPoints(4), fill: half, tail: new LineEnd(LineEndType.Oval)), preset: PresetShape.Line);

        Assert.AreEqual(1, page.Commands(Opcode.PushLayer).Length);
        Assert.AreEqual(new ColorF(1, 0, 0, 1), page.Paints<SolidPaint>().Single().Color);
    }

    private static (Path Line, List<ArrowheadPlacement> Heads, List<ArrowheadPlacement> Tails) Shorten(Path path, ArrowheadShape? head, ArrowheadShape? tail)
    {
        var heads = new List<ArrowheadPlacement>();
        var tails = new List<ArrowheadPlacement>();
        return (LineEndShortening.Shorten(path, head, tail, heads, tails), heads, tails);
    }

    private static Path Polyline(params (float X, float Y)[] points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(points[0].X, points[0].Y));
        foreach ((float x, float y) in points[1..])
        {
            _ = builder.LineTo(new Vector2(x, y));
        }

        return builder.ToPath();
    }

    private static void AssertBox(RectangleF box, float left, float right, float height)
    {
        Assert.AreEqual(left, box.Left, 1e-2f);
        Assert.AreEqual(right, box.Right, 1e-2f);
        Assert.AreEqual(-height / 2, box.Top, 1e-2f);
        Assert.AreEqual(height / 2, box.Bottom, 1e-2f);
    }

    private static void AssertPoint(Vector2 expected, Vector2 actual)
    {
        Assert.AreEqual(expected.X, actual.X, 1e-2f);
        Assert.AreEqual(expected.Y, actual.Y, 1e-2f);
    }
}
