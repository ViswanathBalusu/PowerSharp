// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>
/// The fills of shapes (T24.25.04, TR-SCN-005, spec 24 sections 6.4 and 6.9): snapshots, and next to them where the paints lie on the page. The expected places were
/// worked out by hand from the formulas of the specification for boxes of 100 by 50 points.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-005")]
public sealed class FillSuite
{
    private const double Tolerance = 0.001;

    [TestMethod]
    [Requirement("TR-SCN-001")]
    public void Group_MatchesItsSnapshots()
    {
        SuiteRunner.Run("fills");
    }

    [TestMethod]
    [Requirement("FR-SCN-093")]
    public void Solid_HasTheColorAndTheAlpha()
    {
        using SuitePage page = SuiteRunner.Open("fills", "Solid");

        DrawnCommand opaque = page.Of("opaque").Single();
        DrawnCommand translucent = page.Of("translucent").Single();
        Assert.AreEqual(("FF8000", 1f), (opaque.Color, ((SolidPaint)opaque.Paint!).Color.A));
        Assert.AreEqual(("FF8000", 0.25f), (translucent.Color, ((SolidPaint)translucent.Paint!).Color.A));
        Assert.IsEmpty(page.Of("none"));
    }

    /// <summary>The lid of a can has the fill mode <c>lighten</c>: every component moves by 102/255 to white, so 100, 150, 200 become 162, 192, 222.</summary>
    [TestMethod]
    [Requirement("FR-SCN-092")]
    public void PathModes_ChangeTheColorOfTheirPath()
    {
        using SuitePage page = SuiteRunner.Open("fills", "PathModes");

        Assert.AreEqual("6496C8 A2C0DE", string.Join(' ', page.Of("can").Select(static command => command.Color)));
    }

    /// <summary>With <c>scaled</c> the axis of 45° goes from corner to corner; without, it is at 45° on the page.</summary>
    [TestMethod]
    [Requirement("FR-SCN-094")]
    [DataRow("Linear", "by0", 50, 75, 150, 75)]
    [DataRow("Linear", "by45", 212.5, 37.5, 287.5, 112.5)]
    [DataRow("Linear", "by90", 400, 50, 400, 100)]
    [DataRow("Linear", "by210", 598.32532, 102.90064, 501.67468, 47.09937)]
    [DataRow("Linear_Scaled", "by0", 50, 75, 150, 75)]
    [DataRow("Linear_Scaled", "by45", 200, 50, 300, 100)]
    [DataRow("Linear_Scaled", "by90", 400, 50, 400, 100)]
    [DataRow("Linear_Scaled", "by210", 609.15064, 92.07532, 490.84936, 57.92468)]
    [DataRow("Linear_TileRectangle", "half", 100, 75, 150, 75)]
    [DataRow("Linear_TileRectangle", "double", 200, 75, 400, 75)]
    public void Linear_RunsBetweenTheRightPoints(string fixture, string shape, double x0, double y0, double x1, double y1)
    {
        AssertAxis(fixture, shape, x0, y0, x1, y1);
    }

    /// <summary>The boxes are turned by 90° and mirrored: a gradient that goes along starts at the bottom, one that stays covers the upright rectangle of 50 by 100.</summary>
    [TestMethod]
    [Requirement("FR-SCN-095")]
    [DataRow("turns", 100, 125, 100, 25)]
    [DataRow("stays", 225, 75, 275, 75)]
    [DataRow("undeclared", 400, 125, 400, 25)]
    public void RotateWithShape_DecidesWhetherTheGradientTurns(string shape, double x0, double y0, double x1, double y1)
    {
        AssertAxis("RotateWithShape", shape, x0, y0, x1, y1);
    }

    [TestMethod]
    [Requirement("FR-SCN-094")]
    public void TileRectangle_ThatDoesNotCoverTheBox_IsMirrored()
    {
        using SuitePage page = SuiteRunner.Open("fills", "Linear_TileRectangle");

        Assert.AreEqual(ExtendMode.Reflect, ((LinearGradientPaint)page.Of("half").Single().Paint!).Extend);
        Assert.AreEqual(ExtendMode.Pad, ((LinearGradientPaint)page.Of("double").Single().Paint!).Extend);
    }

    /// <summary>
    /// Three stops with different ends are kept. Two stops follow the curve of the specification: from black to white the light is the share of the normal
    /// distribution between −2 and 4t − 2, which is integrated here, and the gray its root of 2.2.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-094")]
    public void Stops_FollowTheRampOfPowerPoint()
    {
        using SuitePage three = SuiteRunner.Open("fills", "Linear");
        using SuitePage two = SuiteRunner.Open("fills", "Linear_TwoStops");
        GradientStops kept = ((LinearGradientPaint)three.Of("by0").Single().Paint!).Stops;
        GradientStops ramp = ((LinearGradientPaint)two.Of("ramp").Single().Paint!).Stops;

        Assert.AreEqual("0 0.4 1", string.Join(' ', Enumerable.Range(0, kept.Count).Select(i => FormattableString.Invariant($"{kept[i].Offset}"))));
        for (int percent = 0; percent <= 100; percent += 5)
        {
            double t = percent / 100d;
            double expected = Math.Pow(Integrate((4 * t) - 2) / Integrate(2), 1 / 2.2);
            Assert.AreEqual(expected, GrayAt(ramp, t), 1.5 / 255, FormattableString.Invariant($"{percent}%"));
        }

        static double Integrate(double end)
        {
            const int Steps = 2000;
            double step = (end + 2) / Steps;
            return Enumerable.Range(0, Steps).Sum(i => Math.Exp(-Math.Pow(-2 + ((i + 0.5) * step), 2) / 2) * step);
        }

        static double GrayAt(GradientStops stops, double t)
        {
            int next = Enumerable.Range(1, stops.Count - 1).First(i => stops[i].Offset >= t);
            (GradientStop from, GradientStop to) = (stops[next - 1], stops[next]);
            return from.Color.R + ((to.Color.R - from.Color.R) * (t - from.Offset) / (to.Offset - from.Offset));
        }
    }

    /// <summary>The circles go from the focus to the circle around the box, or around the doubled box for a corner.</summary>
    [TestMethod]
    [Requirement("FR-SCN-094")]
    [DataRow("center", 100, 75, 100, 75, 55.9017)]
    [DataRow("TopLeft", 200, 50, 300, 100, 111.8034)]
    [DataRow("TopRight", 450, 50, 350, 100, 111.8034)]
    [DataRow("BottomLeft", 500, 100, 600, 50, 111.8034)]
    [DataRow("BottomRight", 750, 100, 650, 50, 111.8034)]
    public void Circle_StartsAtItsFocus(string shape, double focusX, double focusY, double centerX, double centerY, double radius)
    {
        using SuitePage page = SuiteRunner.Open("fills", "Path_Circle");
        DrawnCommand command = page.Of(shape).Single();
        var paint = (RadialGradientPaint)command.Paint!;

        AssertPoint(focusX, focusY, command.PaintToPage(paint.FocalCenter, paint.Transform));
        AssertPoint(centerX, centerY, command.PaintToPage(paint.Center, paint.Transform));
        Assert.AreEqual(0f, paint.FocalRadius);

        // It is a little larger than it should be where the focus lies on it.
        Assert.AreEqual(radius, paint.Radius, radius / 4000);
    }

    [TestMethod]
    [Requirement("FR-SCN-094")]
    [DataRow("center", 100, 75, 50, 50, 150, 100)]
    [DataRow("TopLeft", 200, 50, 200, 50, 400, 150)]
    [DataRow("TopRight", 450, 50, 250, 50, 450, 150)]
    [DataRow("BottomLeft", 500, 100, 500, 0, 700, 100)]
    [DataRow("BottomRight", 750, 100, 550, 0, 750, 100)]
    public void Rectangles_StartAtTheirFocus(string shape, double focusX, double focusY, double left, double top, double right, double bottom)
    {
        using SuitePage page = SuiteRunner.Open("fills", "Path_Rectangle");
        DrawnCommand command = page.Of(shape).Single();
        var paint = (RectGradientPaint)command.Paint!;

        AssertPoint(focusX, focusY, command.PaintToPage(new PointF(paint.Focus.X, paint.Focus.Y), paint.Transform));
        Assert.AreEqual((0f, 0f), (paint.Focus.Width, paint.Focus.Height));
        AssertPoint(left, top, command.PaintToPage(new PointF(paint.Bounds.Left, paint.Bounds.Top), paint.Transform));
        AssertPoint(right, bottom, command.PaintToPage(new PointF(paint.Bounds.Right, paint.Bounds.Bottom), paint.Transform));
    }

    /// <summary>The bands of a rectangle and an ellipse have paints of their own; those of a triangle follow its outline.</summary>
    [TestMethod]
    [Requirement("FR-SCN-094")]
    public void ShapeGradient_FollowsTheOutline()
    {
        using SuitePage page = SuiteRunner.Open("fills", "Path_Shape");
        DrawnCommand rectangle = page.Of("rectangle").Single();
        DrawnCommand ellipse = page.Of("ellipse").Single();
        DrawnCommand triangle = page.Of("triangle").Single();

        var bands = (RectGradientPaint)rectangle.Paint!;
        AssertPoint(50, 50, rectangle.PaintToPage(new PointF(bands.Bounds.Left, bands.Bounds.Top), bands.Transform));
        AssertPoint(150, 100, rectangle.PaintToPage(new PointF(bands.Bounds.Right, bands.Bounds.Bottom), bands.Transform));
        var circles = (RadialGradientPaint)ellipse.Paint!;
        AssertPoint(250, 75, ellipse.PaintToPage(circles.FocalCenter, circles.Transform));
        AssertPoint(300, 75, ellipse.PaintToPage(new PointF(circles.Center.X + circles.Radius, circles.Center.Y), circles.Transform));
        AssertPoint(250, 100, ellipse.PaintToPage(new PointF(circles.Center.X, circles.Center.Y + circles.Radius), circles.Transform));
        var outline = (ShapeGradientPaint)triangle.Paint!;
        AssertPoint(400, 75, triangle.PaintToPage(new PointF(outline.Focus.X, outline.Focus.Y), outline.Transform));
        Assert.AreEqual(triangle.Path, page.Page.DisplayList.Resources.Paths[outline.Boundary]);
    }

    /// <summary>A tile is 8 cells of 0.75 points, starts at the corner of the page and does not turn; <c>dkVert</c> fills half of its cells.</summary>
    [TestMethod]
    [Requirement("FR-SCN-096")]
    public void Pattern_LiesOnThePage()
    {
        using SuitePage page = SuiteRunner.Open("fills", "Pattern");

        foreach (string name in new[] { "upright", "turned" })
        {
            DrawnCommand command = page.Of(name).Single();
            var paint = (PatternPaint)command.Paint!;
            Assert.AreEqual(new RectangleF(0, 0, 6, 6), paint.TileRect);
            AssertPoint(0, 0, command.PaintToPage(new PointF(0, 0), paint.Transform));
            AssertPoint(6, 0, command.PaintToPage(new PointF(6, 0), paint.Transform));
            AssertPoint(0, 6, command.PaintToPage(new PointF(0, 6), paint.Transform));
        }

        Assert.AreEqual("FFFF00", page.Of("unknown").Single().Color);
        SubList tile = page.Page.DisplayList.Resources.SubLists.AsSpan().ToArray().Single();
        FillPathView[] fills = [.. tile.Commands.ToArray().Select(static command => command.AsFillPath())];
        Assert.HasCount(2, fills);
        Assert.AreEqual(36f, AreaOf(fills[0]), 1e-4f);
        Assert.AreEqual(18f, AreaOf(fills[1]), 1e-4f);

        float AreaOf(FillPathView fill)
        {
            float area = 0;
            foreach (Subpath cells in page.Page.DisplayList.Resources.Paths[fill.Path].EnumerateSubpaths())
            {
                Vector2 size = cells.Points[2] - cells.Points[0];
                area += size.X * size.Y;
            }

            return area;
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-097")]
    [DataRow("stretched", 50, 50, 150, 100, false)]
    [DataRow("inset", 225, 50, 300, 75, false)]
    [DataRow("clipped", 350, 50, 450, 100, true)]
    public void StretchedPicture_CoversTheFillRectangle(string shape, double left, double top, double right, double bottom, bool isClipped)
    {
        using SuitePage page = SuiteRunner.Open("fills", "Picture");
        DrawnCommand image = page.Of(shape).Single();

        Assert.AreEqual(Opcode.DrawImage, image.Opcode);
        AssertPoint(left, top, image.Points[0]);
        AssertPoint(right, bottom, image.Points[2]);
        Assert.HasCount(isClipped ? 1 : 0, image.Clips);
        if (isClipped)
        {
            AssertBox(350, 50, 450, 100, image.Clips[0]);
        }
    }

    /// <summary>40 by 20 pixels are 30 by 15 points and half as wide 15 by 15. The tile at (510, 55) is the first inside of the box, the one before it starts at (495, 40).</summary>
    [TestMethod]
    [Requirement("FR-SCN-097")]
    [Requirement("FR-SCN-214")]
    public void TiledPicture_StartsAtItsOffset()
    {
        using SuitePage page = SuiteRunner.Open("fills", "Picture");
        DrawnCommand tiles = page.Of("tiled").Single();
        var paint = (ImagePaint)tiles.Paint!;

        Assert.AreEqual((0.5f, 1f, ImageTileMode.Tile), (paint.ScaleX, paint.ScaleY, paint.TileMode));
        AssertPoint(495, 40, new Vector2(tiles.Bounds.Left, tiles.Bounds.Top));
        AssertBox(500, 50, 600, 100, tiles.Clips.Single());
    }

    /// <summary>Both children take the gradient over the box of the outer group, also the one that is turned and lies in a group that passes the fill on.</summary>
    [TestMethod]
    [Requirement("FR-SCN-098")]
    public void GroupFill_IsOneGradientOverTheGroup()
    {
        AssertAxis("Group", "left", 50, 75, 300, 75);
        AssertAxis("Group", "right", 50, 75, 300, 75);

        using SuitePage page = SuiteRunner.Open("fills", "Group");
        Assert.AreEqual("left right red", page.Names);
        Assert.AreEqual("C00000", page.Of("red").Single().Color);
    }

    private static void AssertAxis(string fixture, string shape, double x0, double y0, double x1, double y1)
    {
        using SuitePage page = SuiteRunner.Open("fills", fixture);
        DrawnCommand command = page.Of(shape).Single();
        var paint = (LinearGradientPaint)command.Paint!;

        AssertPoint(x0, y0, command.PaintToPage(paint.Start, paint.Transform));
        AssertPoint(x1, y1, command.PaintToPage(paint.End, paint.Transform));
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
