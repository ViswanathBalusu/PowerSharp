// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the composition of local-to-slide transforms through groups (T09.02.02, spec 09 section 6.2, FR-SHP-053, FR-SHP-054,
/// FR-SHP-055): corner positions of twelve configurations against values worked out by hand from section 6.2 (flip about the
/// center, rotate clockwise about the center in y-down space, translate; children scaled into the group's local box before their
/// own rotation), rigidity of every composed matrix, the scaled local box and PS0904 for a zero child extent.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-053")]
[Requirement("FR-SHP-054")]
[Requirement("FR-SHP-055")]
public sealed class TransformComposerTests
{
    private const string ZeroChildExtent = "PS0904";
    private const double Tolerance = 1e-6;

    // cos 30° = √3 / 2 and sin 30° = 1/2, written out.
    private const double Cos30 = 0.86602540378443864676;
    private const double Sin30 = 0.5;

    private static ShapeFrame Frame(long x, long y, long width, long height, double degrees = 0, bool flipH = false, bool flipV = false)
    {
        return new ShapeFrame(new Length(x), new Length(y), new Length(width), new Length(height), Angle.FromDegrees(degrees), flipH, flipV);
    }

    private static Rect2D Space(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
    }

    /// <summary>
    /// Maps the corners of the expected local box (top-left, top-right, bottom-right, bottom-left) and compares them with the
    /// hand-computed slide positions; checks the exact local box and that the matrix is rigid.
    /// </summary>
    private static void AssertPlacement(ShapeTransform transform, double localWidth, double localHeight, params double[] expectedCorners)
    {
        Assert.HasCount(8, expectedCorners);
        Assert.AreEqual(localWidth, transform.LocalWidth, Tolerance, "local box width");
        Assert.AreEqual(localHeight, transform.LocalHeight, Tolerance, "local box height");

        (double X, double Y)[] corners =
        [
            transform.TransformPoint(0, 0),
            transform.TransformPoint(localWidth, 0),
            transform.TransformPoint(localWidth, localHeight),
            transform.TransformPoint(0, localHeight),
        ];
        string[] names = ["top-left", "top-right", "bottom-right", "bottom-left"];
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(expectedCorners[2 * i], corners[i].X, Tolerance, names[i] + " x of " + transform);
            Assert.AreEqual(expectedCorners[(2 * i) + 1], corners[i].Y, Tolerance, names[i] + " y of " + transform);
        }

        AssertRigid(transform);
    }

    // Rigid: the images of the unit axes have length 1 and are perpendicular. Computed here from the entries, then compared with IsRigid.
    private static void AssertRigid(ShapeTransform transform)
    {
        double lengthX = Math.Sqrt((transform.M11 * transform.M11) + (transform.M12 * transform.M12));
        double lengthY = Math.Sqrt((transform.M21 * transform.M21) + (transform.M22 * transform.M22));
        double dot = (transform.M11 * transform.M21) + (transform.M12 * transform.M22);
        Assert.AreEqual(1.0, lengthX, 1e-12, "x axis length of " + transform);
        Assert.AreEqual(1.0, lengthY, 1e-12, "y axis length of " + transform);
        Assert.AreEqual(0.0, dot, 1e-12, "axis dot product of " + transform);
        Assert.IsTrue(transform.IsRigid, transform.ToString());
    }

    // ---- Top-level shapes (section 6.2 step 1) ----

    [TestMethod]
    public void Config01_Unrotated_IsTheFrame()
    {
        ShapeTransform t = TransformComposer.Place(Frame(100, 200, 40, 20));

        AssertPlacement(t, 40, 20, 100, 200, 140, 200, 140, 220, 100, 220);
        Assert.IsFalse(t.IsMirrored);
        Assert.AreEqual(new Size2D(new Length(40), new Length(20)), t.LocalSize);
    }

    [TestMethod]
    public void Config02_FlipHorizontal_MirrorsAboutTheVerticalCenterLine()
    {
        ShapeTransform t = TransformComposer.Place(Frame(100, 200, 40, 20, flipH: true));

        // x → 240 − x about the center x = 120.
        AssertPlacement(t, 40, 20, 140, 200, 100, 200, 100, 220, 140, 220);
        Assert.IsTrue(t.IsMirrored);
    }

    [TestMethod]
    public void Config03_FlipVertical_MirrorsAboutTheHorizontalCenterLine()
    {
        ShapeTransform t = TransformComposer.Place(Frame(100, 200, 40, 20, flipV: true));

        // y → 420 − y about the center y = 210.
        AssertPlacement(t, 40, 20, 100, 220, 140, 220, 140, 200, 100, 200);
        Assert.IsTrue(t.IsMirrored);
    }

    [TestMethod]
    public void Config04_Rotation90_TurnsClockwiseAboutTheCenter()
    {
        ShapeTransform t = TransformComposer.Place(Frame(100, 200, 40, 20, degrees: 90));

        // Center (120, 210); clockwise quarter turn in y-down space maps an offset (dx, dy) to (−dy, dx).
        // (−20, −10) → (10, −20); (20, −10) → (10, 20); (20, 10) → (−10, 20); (−20, 10) → (−10, −20).
        AssertPlacement(t, 40, 20, 130, 190, 130, 230, 110, 230, 110, 190);
        Assert.AreEqual(0.0, t.M11);
        Assert.AreEqual(1.0, t.M12);
        Assert.AreEqual(-1.0, t.M21);
        Assert.AreEqual(0.0, t.M22);
    }

    [TestMethod]
    public void Config05_Rotation30_TurnsClockwiseAboutTheCenter()
    {
        ShapeTransform t = TransformComposer.Place(Frame(0, 0, 200, 100, degrees: 30));

        // Center (100, 50), half extents (100, 50); an offset (dx, dy) maps to (dx·cos − dy·sin, dx·sin + dy·cos).
        AssertPlacement(
            t,
            200,
            100,
            100 + (-100 * Cos30) + (50 * Sin30), 50 + (-100 * Sin30) - (50 * Cos30),
            100 + (100 * Cos30) + (50 * Sin30), 50 + (100 * Sin30) - (50 * Cos30),
            100 + (100 * Cos30) - (50 * Sin30), 50 + (100 * Sin30) + (50 * Cos30),
            100 + (-100 * Cos30) - (50 * Sin30), 50 + (-100 * Sin30) + (50 * Cos30));

        // The same numbers, evaluated: the top-left corner moves up and to the right.
        (double x, double y) = t.TransformPoint(0, 0);
        Assert.AreEqual(38.39745962155614, x, Tolerance);
        Assert.AreEqual(-43.30127018922193, y, Tolerance);
    }

    [TestMethod]
    public void Config06_FlipHorizontalThenRotation90_FlipsBeforeRotating()
    {
        ShapeTransform t = TransformComposer.Place(Frame(100, 200, 40, 20, degrees: 90, flipH: true));

        // Offset (dx, dy) → flip (−dx, dy) → quarter turn (−dy, −dx), around the center (120, 210).
        // (−20, −10) → (10, 20); (20, −10) → (10, −20); (20, 10) → (−10, −20); (−20, 10) → (−10, 20).
        AssertPlacement(t, 40, 20, 130, 230, 130, 190, 110, 190, 110, 230);
        Assert.IsTrue(t.IsMirrored);
    }

    // ---- Children of groups (section 6.2 steps 2 and 3) ----

    [TestMethod]
    public void Config07_NonUniformGroupScale_ScalesTheChildFrame()
    {
        // Group frame 400 × 100 at (1000, 2000) over a child space of 200 × 200: sx = 2, sy = 0.5.
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(1000, 2000, 400, 100), Space(0, 0, 200, 200));
        AutoShape child = frames.Leaf(group, Frame(50, 40, 60, 80));

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(child, frames);

        // L = (100, 20, 120, 40) in the group's local box, then translated by the group offset.
        AssertPlacement(t, 120, 40, 1100, 2020, 1220, 2020, 1220, 2060, 1100, 2060);
        Assert.AreEqual(new Size2D(new Length(120), new Length(40)), t.LocalSize);
    }

    [TestMethod]
    public void Config08_RotatedChildOfANonUniformlyScaledGroup_IsNotSheared()
    {
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(1000, 2000, 400, 100), Space(0, 0, 200, 200));
        AutoShape child = frames.Leaf(group, Frame(50, 40, 60, 80, degrees: 90));

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(child, frames);

        // The child lies on its side, so its width takes sy and its height sx: 30 × 160 about the center (160, 40) in the group.
        // Quarter turn (dx, dy) → (−dy, dx): (−15, −80) → (80, −15); (15, −80) → (80, 15); (15, 80) → (−80, 15); (−15, 80) → (−80, −15);
        // plus (1160, 2040). What shows is 160 wide and 30 tall, the 80 × 60 of the child space scaled by 2 and 0.5.
        AssertPlacement(t, 30, 160, 1240, 2025, 1240, 2055, 1080, 2055, 1080, 2025);
    }

    [TestMethod]
    public void Config09_RotatedGroupWithChildSpaceOffset_RotatesTheChildAboutTheGroupCenter()
    {
        // Group frame 200 × 100 at the origin turned 90°; child space (1000, 1000, 100, 100): sx = 2, sy = 1.
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(0, 0, 200, 100, degrees: 90), Space(1000, 1000, 100, 100));
        AutoShape child = frames.Leaf(group, Frame(1000, 1000, 50, 50));

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(child, frames);

        // L = (0, 0, 100, 50). Its corners in the group's local box are (0, 0), (100, 0), (100, 50), (0, 50); the group turns
        // them about its center (100, 50): offsets (−100, −50) → (50, −100); (0, −50) → (50, 0); (0, 0) → (0, 0); (−100, 0) → (0, −100).
        AssertPlacement(t, 100, 50, 150, -50, 150, 50, 100, 50, 100, -50);
    }

    [TestMethod]
    public void Config10_FlippedChildOfAFlippedGroup_ComposesBothMirrors()
    {
        // Group 100 × 100 flipped vertically over an equal child space (scale 1); child flipped horizontally.
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(0, 0, 100, 100, flipV: true), Space(0, 0, 100, 100));
        AutoShape child = frames.Leaf(group, Frame(10, 20, 30, 40, flipH: true));

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(child, frames);

        // Child flipH about x = 25: corners (40, 20), (10, 20), (10, 60), (40, 60); group flipV about y = 50: y → 100 − y.
        AssertPlacement(t, 30, 40, 40, 80, 10, 80, 10, 40, 40, 40);
        Assert.IsFalse(t.IsMirrored, "Two mirrors make a half turn.");
    }

    [TestMethod]
    public void Config11_ThreeNestingLevels_MultiplyTheScalesWhileEveryMatrixStaysRigid()
    {
        // G1: frame 400 × 400 at (1000, 1000), child space 800 × 800 → scale 0.5.
        // G2 in G1: frame (200, 200, 400, 200) → L = (100, 100, 200, 100); child space 100 × 100 → sx = 2, sy = 1.
        // G3 in G2: frame (10, 10, 50, 50, 90°) lies on its side → 50 × 100 about (70, 35); child space 25 × 50 → sx = 2, sy = 2.
        // Leaf in G3: frame (5, 10, 10, 20) → L = (10, 20, 20, 40).
        var frames = new FrameTable();
        GroupShape g1 = frames.Group(Frame(1000, 1000, 400, 400), Space(0, 0, 800, 800));
        GroupShape g2 = frames.Group(g1, Frame(200, 200, 400, 200), Space(0, 0, 100, 100));
        GroupShape g3 = frames.Group(g2, Frame(10, 10, 50, 50, degrees: 90), Space(0, 0, 25, 50));
        AutoShape leaf = frames.Leaf(g3, Frame(5, 10, 10, 20));

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(leaf, frames);

        // Leaf corners in G3's box: (10, 20), (30, 20), (30, 60), (10, 60). G3 turns its 50 × 100 box about (70, 35) in G2,
        // offsets taken from the box center (25, 50): (−15, −30) → (30, −15) → (100, 20); (5, −30) → (30, 5) → (100, 40);
        // (5, 10) → (−10, 5) → (60, 40); (−15, 10) → (−10, −15) → (60, 20). G2 adds (100, 100), G1 adds (1000, 1000).
        AssertPlacement(t, 20, 40, 1200, 1120, 1200, 1140, 1160, 1140, 1160, 1120);
        Assert.AreEqual(new Size2D(new Length(20), new Length(40)), t.LocalSize);

        // Each level on the way is rigid, and the nested groups' local boxes carry the multiplied scales.
        ShapeTransform t1 = TransformComposer.GetLocalToSlideTransform(g1, frames);
        ShapeTransform t2 = TransformComposer.GetLocalToSlideTransform(g2, frames);
        ShapeTransform t3 = TransformComposer.GetLocalToSlideTransform(g3, frames);
        AssertPlacement(t1, 400, 400, 1000, 1000, 1400, 1000, 1400, 1400, 1000, 1400);
        AssertPlacement(t2, 200, 100, 1100, 1100, 1300, 1100, 1300, 1200, 1100, 1200);
        // G3's own box: offsets from its center (−25, −50) → (50, −25); (25, −50) → (50, 25); (25, 50) → (−50, 25);
        // (−25, 50) → (−50, −25); around (70, 35) in G2, plus (1100, 1100).
        AssertPlacement(t3, 50, 100, 1220, 1110, 1220, 1160, 1120, 1160, 1120, 1110);
    }

    /// <summary>Read from slides that PowerPoint exported: a child of a group that is stretched to twice its width.</summary>
    [TestMethod]
    [DataRow(44.9, false, false)]
    [DataRow(45, false, true)]
    [DataRow(134.9, false, true)]
    [DataRow(135, false, false)]
    [DataRow(224.9, false, false)]
    [DataRow(225, false, true)]
    [DataRow(314.9, false, true)]
    [DataRow(315, false, false)]
    [DataRow(45, true, false)]
    [DataRow(45.1, true, true)]
    [DataRow(135, true, true)]
    [DataRow(135.1, true, false)]
    [DataRow(225, true, false)]
    [DataRow(225.1, true, true)]
    [DataRow(315, true, true)]
    [DataRow(315.1, true, false)]
    public void ChildOnItsSide_SwapsTheScales(double degrees, bool flipHorizontal, bool swaps)
    {
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(0, 0, 80, 30), Space(0, 0, 40, 30));
        AutoShape child = frames.Leaf(group, Frame(12, 9, 18, 10, degrees: degrees, flipH: flipHorizontal));

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(child, frames);

        Assert.AreEqual(swaps ? 18 : 36, t.LocalWidth);
        Assert.AreEqual(swaps ? 20 : 10, t.LocalHeight);
        (double x, double y) = t.TransformPoint(t.LocalWidth / 2, t.LocalHeight / 2);
        Assert.AreEqual(42, x, 1e-9);
        Assert.AreEqual(14, y, 1e-9);
    }

    [TestMethod]
    public void Config12_ZeroChildExtent_UsesScaleOneOnThatAxisAndReportsPS0904()
    {
        // Child space width 0 → sx = 1 (PS0904); height 50 over a box of 100 → sy = 2.
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(0, 0, 100, 100), Space(0, 0, 0, 50));
        AutoShape child = frames.Leaf(group, Frame(10, 10, 20, 20));
        var sink = new CollectingDiagnosticsSink();

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(child, frames, new DiagnosticsReporter(sink));

        // L = (10, 20, 20, 40).
        AssertPlacement(t, 20, 40, 10, 20, 30, 20, 30, 60, 10, 60);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual(ZeroChildExtent, sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
    }

    // ---- Other properties ----

    [TestMethod]
    public void ZeroChildHeight_AlsoUsesScaleOne_AndEachGroupIsReportedOnce()
    {
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(0, 0, 100, 100), Space(0, 0, 50, 0));
        AutoShape first = frames.Leaf(group, Frame(10, 10, 20, 20));
        AutoShape second = frames.Leaf(group, Frame(30, 30, 10, 10));
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(first, frames, reporter);
        _ = TransformComposer.GetLocalToSlideTransform(second, frames, reporter);

        // sx = 2, sy = 1: L = (20, 10, 40, 20).
        AssertPlacement(t, 40, 20, 20, 10, 60, 10, 60, 30, 20, 30);
        Assert.HasCount(1, sink.Diagnostics, "The repeat for the same group is de-duplicated.");
    }

    [TestMethod]
    public void NonZeroChildExtents_ReportNothing_AndAMissingReporterIsAllowed()
    {
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(0, 0, 100, 100), Space(0, 0, 100, 100));
        AutoShape child = frames.Leaf(group, Frame(10, 10, 20, 20));
        var sink = new CollectingDiagnosticsSink();

        _ = TransformComposer.GetLocalToSlideTransform(child, frames, new DiagnosticsReporter(sink));
        Assert.IsEmpty(sink.Diagnostics);

        GroupShape zero = frames.Group(Frame(0, 0, 100, 100), Space(0, 0, 0, 0));
        AutoShape inZero = frames.Leaf(zero, Frame(10, 10, 20, 20));
        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(inZero, frames);
        AssertPlacement(t, 20, 20, 10, 10, 30, 10, 30, 30, 10, 30);
    }

    [TestMethod]
    public void FlippingBothWays_EqualsAHalfTurn()
    {
        ShapeTransform flipped = TransformComposer.Place(Frame(100, 200, 40, 20, flipH: true, flipV: true));

        // A half turn about (120, 210): (x, y) → (240 − x, 420 − y).
        AssertPlacement(flipped, 40, 20, 140, 220, 100, 220, 100, 200, 140, 200);
        Assert.IsFalse(flipped.IsMirrored);
        Assert.AreEqual(TransformComposer.Place(Frame(100, 200, 40, 20, degrees: 180)), flipped);
    }

    [TestMethod]
    public void Rotation30InANonUniformlyScaledGroup_StaysRigid()
    {
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(0, 0, 400, 100, degrees: 30, flipH: true), Space(0, 0, 200, 200));
        AutoShape child = frames.Leaf(group, Frame(50, 40, 60, 80, degrees: 30));

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(child, frames);

        // L = (100, 20, 120, 40, 30°): the child keeps its scaled 120 × 40 box; its top-left corner, offset (−60, −20) from
        // the child center (160, 40), turns to (−60·cos + 20·sin, −60·sin − 20·cos) in the group. The group then mirrors about
        // its center x = 200 and turns 30° about (200, 50).
        double gx = 160 + (-60 * Cos30) + (20 * Sin30);
        double gy = 40 + (-60 * Sin30) - (20 * Cos30);
        double dx = -(gx - 200);
        double dy = gy - 50;
        (double x, double y) = t.TransformPoint(0, 0);
        Assert.AreEqual(200 + (dx * Cos30) - (dy * Sin30), x, Tolerance);
        Assert.AreEqual(50 + (dx * Sin30) + (dy * Cos30), y, Tolerance);
        Assert.AreEqual(120, t.LocalWidth, Tolerance);
        Assert.AreEqual(40, t.LocalHeight, Tolerance);
        AssertRigid(t);
        Assert.IsTrue(t.IsMirrored);
    }

    [TestMethod]
    public void LocalSize_RoundsTheScaledBoxToTheNearestEmu()
    {
        // Scale 0.5: 3 × 5 becomes 1.5 × 2.5, which round away from zero to 2 × 3.
        var frames = new FrameTable();
        GroupShape group = frames.Group(Frame(0, 0, 100, 100), Space(0, 0, 200, 200));
        AutoShape child = frames.Leaf(group, Frame(0, 0, 3, 5));

        ShapeTransform t = TransformComposer.GetLocalToSlideTransform(child, frames);

        Assert.AreEqual(1.5, t.LocalWidth);
        Assert.AreEqual(2.5, t.LocalHeight);
        Assert.AreEqual(new Size2D(new Length(2), new Length(3)), t.LocalSize);
    }

    [TestMethod]
    public void DefaultTransform_IsNotRigid_AndFormatsInvariantly()
    {
        Assert.IsFalse(default(ShapeTransform).IsRigid);
        Assert.AreEqual(default(Size2D), default(ShapeTransform).LocalSize);

        ShapeTransform t = TransformComposer.Place(Frame(100, 200, 40, 20, flipH: true));
        Assert.AreEqual("[-1, 0; 0, 1; 140, 200] local 40 × 20", t.ToString());
    }

    [TestMethod]
    public void ArgumentsAreChecked()
    {
        var frames = new FrameTable();
        Assert.ThrowsExactly<ArgumentNullException>(() => TransformComposer.GetLocalToSlideTransform(null!, frames));
        Assert.ThrowsExactly<ArgumentNullException>(() => TransformComposer.GetLocalToSlideTransform(new AutoShape(), null!));
    }

    /// <summary>A frame source backed by tables, standing in for the effective-frame resolution of later tasks.</summary>
    private sealed class FrameTable : IShapeFrameSource
    {
        private readonly Dictionary<Shape, ShapeFrame> _frames = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<GroupShape, Rect2D> _childSpaces = new(ReferenceEqualityComparer.Instance);

        public GroupShape Group(ShapeFrame frame, Rect2D childSpace)
        {
            var group = new GroupShape();
            _frames.Add(group, frame);
            _childSpaces.Add(group, childSpace);
            return group;
        }

        public GroupShape Group(GroupShape parent, ShapeFrame frame, Rect2D childSpace)
        {
            GroupShape group = Group(frame, childSpace);
            parent.Shapes.Add(group);
            return group;
        }

        public AutoShape Leaf(GroupShape parent, ShapeFrame frame)
        {
            var shape = new AutoShape();
            _frames.Add(shape, frame);
            parent.Shapes.Add(shape);
            return shape;
        }

        public ShapeFrame GetFrame(Shape shape)
        {
            return _frames[shape];
        }

        public Rect2D GetChildSpace(GroupShape group)
        {
            return _childSpaces[group];
        }
    }
}
