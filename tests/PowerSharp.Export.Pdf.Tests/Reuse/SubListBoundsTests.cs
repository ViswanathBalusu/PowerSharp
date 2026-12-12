// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Reuse;

/// <summary>
/// Tests of <see cref="SubListBounds"/> (T27.07.01): the <c>/BBox</c> of a Form XObject is the union of what the sub-list paints in its own
/// space, without clips. The expected boxes are worked out by hand from the geometry of each scene.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SubListBoundsTests
{
    private const double Tolerance = 1e-3;

    private static readonly SizeF s_pageSize = new(200, 100);
    private static readonly ColorF s_red = new(1, 0, 0, 1);

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    private static void AssertBox(double minX, double minY, double maxX, double maxY, SubListBox actual)
    {
        Assert.AreEqual(minX, actual.MinX, Tolerance);
        Assert.AreEqual(minY, actual.MinY, Tolerance);
        Assert.AreEqual(maxX, actual.MaxX, Tolerance);
        Assert.AreEqual(maxY, actual.MaxY, Tolerance);
    }

    private static SubListBox Measure(Action<DisplayListBuilder, DisplayListBuilder> record)
    {
        DisplayListBuilder page = new(s_pageSize);
        DisplayListBuilder sub = page.BeginSubList();
        record(page, sub);
        SubListId id = sub.EndSubList();
        return SubListBounds.Compute(page.Build(), id);
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Fill_IsTheBoxOfItsPath()
    {
        SubListBox box = Measure((page, sub) => sub.FillPath(page.AddPath(Rect(10, 10, 30, 20)), page.AddPaint(new SolidPaint(s_red))));
        AssertBox(10, 10, 40, 30, box);
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Transform_MapsTheBoxOfTheScope()
    {
        // x' = 2x + 5, y' = 2y + 5 for (10, 10) to (40, 30).
        SubListBox box = Measure((page, sub) =>
        {
            sub.PushTransform(new Matrix3x2(2, 0, 0, 2, 5, 5));
            sub.FillPath(page.AddPath(Rect(10, 10, 30, 20)), page.AddPaint(new SolidPaint(s_red)));
            sub.PopTransform();
        });
        AssertBox(25, 25, 85, 65, box);
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void TransformEnds_WithItsScope()
    {
        SubListBox box = Measure((page, sub) =>
        {
            sub.PushTransform(Matrix3x2.CreateTranslation(100, 0));
            sub.PopTransform();
            sub.FillPath(page.AddPath(Rect(10, 10, 30, 20)), page.AddPaint(new SolidPaint(s_red)));
        });
        AssertBox(10, 10, 40, 30, box);
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Rotation_GivesTheBoxOfTheTurnedPath()
    {
        // The matrix [0 1 -1 0 0 0] maps (x, y) to (-y, x): x' from -30 to -10, y' from 10 to 40.
        SubListBox box = Measure((page, sub) =>
        {
            sub.PushTransform(new Matrix3x2(0, 1, -1, 0, 0, 0));
            sub.FillPath(page.AddPath(Rect(10, 10, 30, 20)), page.AddPaint(new SolidPaint(s_red)));
            sub.PopTransform();
        });
        AssertBox(-30, 10, -10, 40, box);
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Stroke_GrowsByHalfTheWidthTimesTheReach()
    {
        var line = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).ToPath();

        // Round joins and flat caps: the reach is 1, so 2 points on every side of a width of 4.
        SubListBox round = Measure((page, sub) => sub.StrokePath(page.AddPath(line), page.AddStroke(new StrokeStyle(4, StrokeCap.Flat, StrokeJoin.Round)), page.AddPaint(new SolidPaint(s_red))));
        AssertBox(-2, -2, 12, 2, round);

        // Miter joins with a limit of 3: 4 / 2 * 3 = 6.
        SubListBox miter = Measure((page, sub) => sub.StrokePath(page.AddPath(line), page.AddStroke(new StrokeStyle(4, StrokeCap.Flat, StrokeJoin.Miter, 3)), page.AddPaint(new SolidPaint(s_red))));
        AssertBox(-6, -6, 16, 6, miter);

        // A hairline is one device pixel wide: one point on every side.
        SubListBox hairline = Measure((page, sub) => sub.StrokePath(page.AddPath(line), page.AddStroke(StrokeStyle.Hairline), page.AddPaint(new SolidPaint(s_red))));
        AssertBox(-1, -1, 11, 1, hairline);
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Stroke_GrowsWithTheStretchOfTheTransform()
    {
        var line = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).ToPath();
        SubListBox box = Measure((page, sub) =>
        {
            sub.PushTransform(new Matrix3x2(3, 0, 0, 3, 0, 0));
            sub.StrokePath(page.AddPath(line), page.AddStroke(new StrokeStyle(4, StrokeCap.Flat, StrokeJoin.Round)), page.AddPaint(new SolidPaint(s_red)));
            sub.PopTransform();
        });

        // The line runs from (0, 0) to (30, 0); half the width of 4 is 2, stretched by 3.
        AssertBox(-6, -6, 36, 6, box);
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void DrawnSubList_IsPlacedByItsMatrix()
    {
        SubListBox box = Measure((page, sub) =>
        {
            DisplayListBuilder inner = page.BeginSubList();
            inner.FillPath(page.AddPath(Rect(10, 10, 30, 20)), page.AddPaint(new SolidPaint(s_red)));
            SubListId innerId = inner.EndSubList();
            sub.DrawList(innerId, Matrix3x2.CreateTranslation(100, 0));
            sub.FillPath(page.AddPath(Rect(0, 0, 5, 5)), page.AddPaint(new SolidPaint(s_red)));
        });
        AssertBox(0, 0, 140, 30, box);
    }

    [TestMethod]
    public void Clip_DoesNotShrinkTheBox()
    {
        // The Form XObject is drawn under other clips, so its own box must not depend on one.
        SubListBox box = Measure((page, sub) =>
        {
            sub.PushClip(page.AddPath(Rect(0, 0, 20, 20)));
            sub.FillPath(page.AddPath(Rect(10, 10, 30, 20)), page.AddPaint(new SolidPaint(s_red)));
            sub.PopClip();
        });
        AssertBox(10, 10, 40, 30, box);
    }

    [TestMethod]
    public void SubListThatPaintsNothing_IsEmpty()
    {
        SubListBox box = Measure((_, _) => { });
        Assert.IsTrue(box.IsEmpty);
    }

    [TestMethod]
    public void BoxFarBeyondTheRealRange_IsClamped()
    {
        SubListBox box = Measure((page, sub) => sub.FillPath(page.AddPath(Rect(-1e6f, 10, 2e6f, 20)), page.AddPaint(new SolidPaint(s_red))));
        AssertBox(-SubListBounds.Limit, 10, SubListBounds.Limit, 30, box);
    }

    [TestMethod]
    public void UnboundedBox_IsALimitSquare()
    {
        AssertBox(-SubListBounds.Limit, -SubListBounds.Limit, SubListBounds.Limit, SubListBounds.Limit, SubListBox.Unbounded);
    }
}
