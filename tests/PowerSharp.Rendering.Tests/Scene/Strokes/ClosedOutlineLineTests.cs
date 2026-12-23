// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>Where the dashes of closed outlines start, and the joins of the presets that are drawn pointed (T10.08.01, T10.08.02, RR-FMT-019, RR-FMT-020).</summary>
[TestClass]
public sealed class ClosedOutlineLineTests
{
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);

    [TestMethod]
    public void Move_StartsAClosedFigureAtItsLastCorner()
    {
        var box = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(100, 0)).LineTo(new(100, 60)).LineTo(new(0, 60)).Close().ToPath();

        Path moved = DashStart.Move(box);

        CollectionAssert.AreEqual(new Vector2[] { new(0, 60), new(0, 0), new(100, 0), new(100, 60), new(0, 60) }, moved.Points.ToArray());
        Assert.AreEqual(PathVerb.Close, moved.Verbs[^1]);
        Assert.AreEqual(box.Bounds, moved.Bounds);
    }

    /// <summary>Open figures stay, and so does one that ends where it started; every figure of a path is looked at by itself.</summary>
    [TestMethod]
    public void Move_KeepsOtherFigures()
    {
        var open = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(100, 0)).LineTo(new(100, 60)).ToPath();
        var round = new PathBuilder().MoveTo(Vector2.Zero).CubicTo(new(50, 0), new(50, 50), new(0, 50)).CubicTo(new(-50, 50), new(-50, 0), Vector2.Zero).Close().ToPath();
        var both = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(9, 0)).MoveTo(new(20, 0)).LineTo(new(30, 0)).LineTo(new(30, 9)).Close().ToPath();

        CollectionAssert.AreEqual(open.Points.ToArray(), DashStart.Move(open).Points.ToArray());
        CollectionAssert.AreEqual(round.Points.ToArray(), DashStart.Move(round).Points.ToArray());
        CollectionAssert.AreEqual(new Vector2[] { new(0, 0), new(9, 0), new(30, 9), new(20, 0), new(30, 0), new(30, 9) }, DashStart.Move(both).Points.ToArray());
    }

    /// <summary>
    /// A line of 4 points with <c>dash</c> has the period 7 × 4 = 28. On a closed outline round caps start it a width before the outline, which is 24 into
    /// the pattern; flat caps and open lines start with a dash.
    /// </summary>
    [TestMethod]
    [DataRow(PresetShape.Rectangle, LineCap.Round, PenAlignment.Center, 4, 28, 24)]
    [DataRow(PresetShape.Rectangle, LineCap.Flat, PenAlignment.Center, 4, 28, 0)]
    [DataRow(PresetShape.Line, LineCap.Round, PenAlignment.Center, 4, 28, 0)]
    [DataRow(PresetShape.Rectangle, LineCap.Flat, PenAlignment.Inset, 8, 56, 0)]
    [DataRow(PresetShape.Rectangle, LineCap.Round, PenAlignment.Inset, 8, 56, 48)]
    public void Dashes_StartAndPeriod(PresetShape preset, LineCap cap, PenAlignment alignment, double strokeWidth, double period, double offset)
    {
        StrokeStyle style = GetStroke(preset, new LineProperties(Length.FromPoints(4), cap, alignment: alignment, fill: Fill.Solid(s_black), dash: LineDash.Preset(PresetLineDash.Dash)));

        Assert.AreEqual(strokeWidth, style.Width, 1e-3);
        Assert.AreEqual(period, style.DashArray.ToArray().Sum(), 0.02);
        Assert.AreEqual(offset, style.DashOffset, 0.02);
    }

    /// <summary>PowerPoint draws the round joins of arrows and stars pointed; a bevel and the joins of other shapes stay.</summary>
    [TestMethod]
    [DataRow(PresetShape.RightArrow, "round", StrokeJoin.Miter)]
    [DataRow(PresetShape.Star5, "round", StrokeJoin.Miter)]
    [DataRow(PresetShape.RightArrow, "bevel", StrokeJoin.Bevel)]
    [DataRow(PresetShape.Rectangle, "round", StrokeJoin.Round)]
    [DataRow(PresetShape.LeftArrow, "round", StrokeJoin.Round)]
    [DataRow(PresetShape.Triangle, "round", StrokeJoin.Round)]
    public void Joins_OfPresets(PresetShape preset, string join, StrokeJoin expected)
    {
        StrokeStyle style = GetStroke(preset, new LineProperties(Length.FromPoints(4), fill: Fill.Solid(s_black), join: join == "round" ? LineJoin.Round : LineJoin.Bevel));

        Assert.AreEqual(expected, style.Join);
        Assert.AreEqual(8f, StrokeStyleMapper.Map(new LineProperties(join: LineJoin.Miter())).MiterLimit);
    }

    [TestMethod]
    public void Joins_OfACustomGeometry_AreThoseOfTheLine()
    {
        var shape = new AutoShape { Geometry = CustomGeometry.CreateBuilder().BeginPath(new Length(100), new Length(100)).MoveTo(default, default).LineTo(new Length(100), default).Close().EndPath().Build() };
        var line = new LineProperties(join: LineJoin.Round);

        Assert.AreSame(line, PresetJoins.Apply(shape, line));
    }

    private static StrokeStyle GetStroke(PresetShape preset, LineProperties line)
    {
        return StrokeStyleMapperTests.Draw(line, preset: preset).DisplayList.Resources.Strokes[new StrokeId(0)];
    }
}
