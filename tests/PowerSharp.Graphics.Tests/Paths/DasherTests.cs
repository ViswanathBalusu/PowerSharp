// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-027")]
[Requirement("NFR-DLS-003")]
[Requirement("TR-DLS-003")]
public sealed class DasherTests
{
    private const float Tolerance = 0.1f;

    // ---- Straight lines ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void StraightLine_SplitsAtDashBoundariesAndSumsToTheOnLength()
    {
        Path line = Line(0, 0, 100, 0);

        List<Dash> dashes = Run(line, [10f, 5f], 0f);

        Assert.AreEqual(7, dashes.Count);
        for (int i = 0; i < 7; i++)
        {
            Assert.AreEqual(2, dashes[i].Points.Length);
            Assert.AreEqual(15f * i, dashes[i].Points[0].X, 1e-4f);
            Assert.AreEqual(0f, dashes[i].Points[0].Y);
            Assert.AreEqual((15f * i) + 10f, dashes[i].Points[1].X, 1e-4f);
            Assert.AreEqual(0f, dashes[i].Points[1].Y);
        }

        Assert.AreEqual(70.0, TotalLength(dashes), 1e-3);
    }

    [TestMethod]
    public void StraightLine_DashEndingExactlyAtTheEndCountsAsTheOriginalEnd()
    {
        // The seventh dash ends at 100 exactly; a gap that ends at the path end (length 90, gap [85, 90]) starts no dash.
        List<Dash> exact = Run(Line(0, 0, 100, 0), [10f, 5f], 0f);
        Assert.IsTrue(exact[^1].Run.EndIsSubpathEnd);
        Assert.IsFalse(exact[0].Run.EndIsSubpathEnd);
        Assert.IsTrue(exact[0].Run.StartIsSubpathEnd);
        Assert.IsFalse(exact[1].Run.StartIsSubpathEnd);

        List<Dash> gapAtEnd = Run(Line(0, 0, 90, 0), [10f, 5f], 0f);
        Assert.AreEqual(6, gapAtEnd.Count);
        Assert.AreEqual(85f, gapAtEnd[^1].Points[1].X, 1e-4f);
        Assert.IsFalse(gapAtEnd[^1].Run.EndIsSubpathEnd);

        // A dash cut by the end of the path ends at the original end.
        List<Dash> cut = Run(Line(0, 0, 97, 0), [10f, 5f], 0f);
        Assert.AreEqual(7, cut.Count);
        Assert.AreEqual(97f, cut[^1].Points[1].X, 1e-4f);
        Assert.IsTrue(cut[^1].Run.EndIsSubpathEnd);
    }

    [TestMethod]
    public void Offset_IsTakenModuloThePatternLength()
    {
        // Pattern length 15, offset 37 -> 7: the first dash has 3 left.
        List<Dash> large = Run(Line(0, 0, 40, 0), [10f, 5f], 37f);
        List<Dash> plain = Run(Line(0, 0, 40, 0), [10f, 5f], 7f);
        AssertSame(plain, large);

        Assert.AreEqual(4, large.Count);
        Assert.AreEqual(0f, large[0].Points[0].X);
        Assert.AreEqual(3f, large[0].Points[1].X, 1e-5f);
        Assert.AreEqual(8f, large[1].Points[0].X, 1e-5f);
        Assert.AreEqual(18f, large[1].Points[1].X, 1e-5f);
        Assert.AreEqual(23f, large[2].Points[0].X, 1e-5f);
        Assert.AreEqual(33f, large[2].Points[1].X, 1e-5f);
        Assert.AreEqual(38f, large[3].Points[0].X, 1e-5f);
        Assert.AreEqual(40f, large[3].Points[1].X, 1e-5f);
        Assert.IsTrue(large[3].Run.EndIsSubpathEnd);
    }

    [TestMethod]
    public void OffsetInsideTheGap_StartsWithTheRestOfTheGap()
    {
        // Offset 12 is 2 into the 5-unit gap: the first dash starts at 3.
        List<Dash> dashes = Run(Line(0, 0, 30, 0), [10f, 5f], 12f);

        Assert.AreEqual(2, dashes.Count);
        Assert.AreEqual(3f, dashes[0].Points[0].X, 1e-5f);
        Assert.AreEqual(13f, dashes[0].Points[1].X, 1e-5f);
        Assert.IsFalse(dashes[0].Run.StartIsSubpathEnd);
        Assert.AreEqual(18f, dashes[1].Points[0].X, 1e-5f);
        Assert.AreEqual(28f, dashes[1].Points[1].X, 1e-5f);
    }

    [TestMethod]
    public void NegativeOffset_CountsBackwardsFromTheEndOfThePattern()
    {
        // -3 is 12 into a pattern of length 15: 2 into the gap, so the first dash starts at 3.
        List<Dash> negative = Run(Line(0, 0, 30, 0), [10f, 5f], -3f);
        List<Dash> positive = Run(Line(0, 0, 30, 0), [10f, 5f], 12f);
        AssertSame(positive, negative);

        // -18 is the same position again, whole patterns away.
        AssertSame(positive, Run(Line(0, 0, 30, 0), [10f, 5f], -18f));

        // -1 is 14 into the pattern: 4 into the 5-unit gap, so the next dash starts after 1.
        List<Dash> minusOne = Run(Line(0, 0, 30, 0), [10f, 5f], -1f);
        Assert.AreEqual(1f, minusOne[0].Points[0].X, 1e-5f);
    }

    [TestMethod]
    public void OffsetExactlyOnADashBoundary_StartsTheNextElement()
    {
        // Offset 10 is exactly the end of the first dash: the path starts in the gap.
        List<Dash> dashes = Run(Line(0, 0, 30, 0), [10f, 5f], 10f);
        Assert.AreEqual(5f, dashes[0].Points[0].X, 1e-5f);

        // An offset of one whole pattern changes nothing.
        AssertSame(Run(Line(0, 0, 30, 0), [10f, 5f], 0f), Run(Line(0, 0, 30, 0), [10f, 5f], 15f));
    }

    [TestMethod]
    public void LongPattern_LeavesShortPathInsideOneDash()
    {
        List<Dash> dashes = Run(Line(0, 0, 10, 0), [100f, 100f], 0f);

        Assert.AreEqual(1, dashes.Count);
        Assert.AreEqual(2, dashes[0].Points.Length);
        Assert.IsTrue(dashes[0].Run.StartIsSubpathEnd);
        Assert.IsTrue(dashes[0].Run.EndIsSubpathEnd);
        Assert.IsFalse(dashes[0].Run.IsClosed);
    }

    // ---- Corners and subpaths -------------------------------------------------------------------------------------------

    [TestMethod]
    public void DashSpanningACorner_KeepsTheVertexAsAnInteriorPoint()
    {
        var corner = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10)).ToPath();

        List<Dash> dashes = Run(corner, [14f, 100f], 0f);

        Assert.AreEqual(1, dashes.Count);
        CollectionAssert.AreEqual(new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 4) }, dashes[0].Points);
        Assert.IsTrue(dashes[0].Run.StartIsSubpathEnd);
        Assert.IsFalse(dashes[0].Run.EndIsSubpathEnd);

        // A dash that starts after the corner has no vertex, one that ends exactly at the corner ends there.
        List<Dash> shifted = Run(corner, [4f, 3f], 0f);
        Assert.AreEqual(3, shifted.Count);
        CollectionAssert.AreEqual(new[] { new Vector2(0, 0), new Vector2(4, 0) }, shifted[0].Points);
        CollectionAssert.AreEqual(new[] { new Vector2(7, 0), new Vector2(10, 0), new Vector2(10, 1) }, shifted[1].Points);
        CollectionAssert.AreEqual(new[] { new Vector2(10, 4), new Vector2(10, 8) }, shifted[2].Points);
    }

    [TestMethod]
    public void EachSubpathRestartsThePattern()
    {
        var two = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(12, 0))
            .MoveTo(new Vector2(0, 10)).LineTo(new Vector2(12, 10))
            .ToPath();

        List<Dash> dashes = Run(two, [5f, 3f], 2f);

        // Offset 2: dashes at [0,3], [6,11] on each line (a gap [3,6], a dash [6,11], a gap [11,14]).
        Assert.AreEqual(4, dashes.Count);
        Assert.AreEqual(0f, dashes[0].Points[0].X);
        Assert.AreEqual(3f, dashes[0].Points[1].X, 1e-5f);
        Assert.AreEqual(6f, dashes[1].Points[0].X, 1e-5f);
        Assert.AreEqual(11f, dashes[1].Points[1].X, 1e-5f);
        Assert.AreEqual(10f, dashes[2].Points[0].Y);
        Assert.AreEqual(0f, dashes[2].Points[0].X);
        Assert.AreEqual(3f, dashes[2].Points[1].X, 1e-5f);
        Assert.IsTrue(dashes[0].Run.StartIsSubpathEnd);
        Assert.IsTrue(dashes[2].Run.StartIsSubpathEnd);
        Assert.IsFalse(dashes[1].Run.EndIsSubpathEnd);
        Assert.IsFalse(dashes[3].Run.EndIsSubpathEnd);
        Assert.AreEqual(dashes[2].Run.Start, dashes[1].Run.Start + dashes[1].Run.Count);
    }

    [TestMethod]
    public void CapMarking_FollowsCapsOnDashes()
    {
        List<Dash> dashes = Run(Line(0, 0, 97, 0), [10f, 5f], 0f);

        // The first dash starts at the original start, the last ends at the original end, the others have neither.
        for (int i = 0; i < dashes.Count; i++)
        {
            DashRun run = dashes[i].Run;
            bool first = i == 0;
            bool last = i == dashes.Count - 1;

            Assert.IsTrue(run.HasStartCap(true));
            Assert.IsTrue(run.HasEndCap(true));
            Assert.AreEqual(first, run.HasStartCap(false));
            Assert.AreEqual(last, run.HasEndCap(false));
        }

        // A closed run has no ends and no caps either way.
        var closed = new DashRun(0, 4, true, false, false);
        Assert.IsFalse(closed.HasStartCap(true));
        Assert.IsFalse(closed.HasEndCap(true));
        Assert.IsFalse(closed.HasStartCap(false));
    }

    [TestMethod]
    public void StrokeStyleOverload_UsesItsPattern()
    {
        var style = new StrokeStyle(2f, dashArray: [10f, 5f], dashOffset: 7f);
        Path line = Line(0, 0, 40, 0);

        var points = new ArrayBufferWriter<Vector2>();
        var runs = new ArrayBufferWriter<DashRun>();
        Dasher.Dash(line, style, Tolerance, points, runs);

        AssertSame(Run(line, [10f, 5f], 7f), Collect(points, runs));
    }

    // ---- Closed subpaths ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ClosedSubpath_ContinuesThePatternAcrossTheClosingSegment()
    {
        // A 10 x 10 square: perimeter 40, the closing segment is the last 10 units on the left side.
        // Pattern [15, 5]: dashes [0,15] and [20,35]; the gap [35,40] covers part of the closing segment.
        List<Dash> dashes = Run(Square(), [15f, 5f], 0f);

        Assert.AreEqual(2, dashes.Count);
        CollectionAssert.AreEqual(new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 5) }, dashes[0].Points);
        CollectionAssert.AreEqual(new[] { new Vector2(10, 10), new Vector2(0, 10), new Vector2(0, 5) }, dashes[1].Points);
        foreach (Dash dash in dashes)
        {
            Assert.IsFalse(dash.Run.IsClosed);
            Assert.IsFalse(dash.Run.StartIsSubpathEnd);
            Assert.IsFalse(dash.Run.EndIsSubpathEnd);
        }
    }

    [TestMethod]
    public void ClosedSubpath_DashReachingTheStartContinuesIntoTheFirstDash()
    {
        // Pattern [12, 6]: dashes [0,12], [18,30], [36,48]. The third crosses the start point (at 40) and is the first dash's
        // continuation, so the first dash is not emitted on its own and the merged dash comes last.
        List<Dash> dashes = Run(Square(), [12f, 6f], 0f);

        Assert.AreEqual(2, dashes.Count);
        CollectionAssert.AreEqual(new[] { new Vector2(10, 8), new Vector2(10, 10), new Vector2(0, 10) }, dashes[0].Points);

        // [36,40] on the left side from (0,4) to the start (0,0); the start joins the first dash [0,12]: (10,0), (10,2).
        CollectionAssert.AreEqual(
            new[] { new Vector2(0, 4), new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 2) },
            dashes[1].Points);
        Assert.IsFalse(dashes[1].Run.IsClosed);
        Assert.IsFalse(dashes[1].Run.StartIsSubpathEnd);
        Assert.IsFalse(dashes[1].Run.EndIsSubpathEnd);
        Assert.IsFalse(dashes[1].Run.HasStartCap(false));

        // Dash lengths: [18,30] is 12 and the merged [36,40] + [0,12] is 16.
        Assert.AreEqual(12.0, PolylineLength(dashes[0].Points), 1e-4);
        Assert.AreEqual(16.0, PolylineLength(dashes[1].Points), 1e-4);
    }

    [TestMethod]
    public void ClosedSubpath_InsideOneDashIsOneClosedRun()
    {
        List<Dash> dashes = Run(Square(), [100f, 1f], 0f);

        Assert.AreEqual(1, dashes.Count);
        Assert.IsTrue(dashes[0].Run.IsClosed);
        Assert.IsFalse(dashes[0].Run.StartIsSubpathEnd);
        Assert.IsFalse(dashes[0].Run.EndIsSubpathEnd);
        CollectionAssert.AreEqual(new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 10), new Vector2(0, 10) }, dashes[0].Points);
    }

    [TestMethod]
    public void ClosedSubpath_StartingInAGapNeedsNoMerge()
    {
        // The pattern [10, 5] at offset 11 starts 1 into the gap.
        List<Dash> dashes = Run(Square(), [10f, 5f], 11f);

        // Gap [0,4], dash [4,14], gap [14,19], dash [19,29], gap [29,34], dash [34,44] crosses the start but starts in a gap, so it
        // simply ends at the start point (40) as a dash of its own.
        Assert.AreEqual(3, dashes.Count);
        Assert.AreEqual(new Vector2(4, 0), dashes[0].Points[0]);
        Assert.AreEqual(new Vector2(0, 6), dashes[2].Points[0]);
        Assert.AreEqual(new Vector2(0, 0), dashes[2].Points[^1]);
        Assert.IsFalse(dashes[2].Run.EndIsSubpathEnd);
        Assert.IsFalse(dashes[0].Run.StartIsSubpathEnd);
    }

    [TestMethod]
    public void ClosedSubpath_DashEndingExactlyAtTheStartIsNotMerged()
    {
        // Perimeter 40 with [10, 10]: dashes [0,10], [20,30]; the gap [30,40] ends at the start. Dash [20,30] ends before it.
        List<Dash> dashes = Run(Square(), [10f, 10f], 0f);
        Assert.AreEqual(2, dashes.Count);

        // Perimeter 40 with [20, 20]: dash [0,20], gap [20,40]; one dash that starts at the start point.
        Assert.AreEqual(1, Run(Square(), [20f, 20f], 0f).Count);

        // Perimeter 40 with [5, 15] at offset 5: gap [0,15], dash [15,20], gap [20,35], dash [35,40]. The last dash ends exactly at the
        // start point, where the first element is a gap, so nothing merges.
        List<Dash> touching = Run(Square(), [5f, 15f], 5f);
        Assert.AreEqual(2, touching.Count);
        Assert.AreEqual(new Vector2(0, 5), touching[1].Points[0]);
        Assert.AreEqual(new Vector2(0, 0), touching[1].Points[^1]);
    }

    [TestMethod]
    public void ClosedSubpath_ExplicitClosingPointGivesTheSameDashes()
    {
        Path implicitClose = Square();
        var explicitClose = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10)).LineTo(new Vector2(0, 10)).LineTo(new Vector2(0, 0)).Close()
            .ToPath();

        foreach (float[] pattern in new float[][] { [15f, 5f], [12f, 6f], [100f, 1f] })
        {
            List<Dash> a = Run(implicitClose, pattern, 0f);
            List<Dash> b = Run(explicitClose, pattern, 0f);

            Assert.AreEqual(a.Count, b.Count);
            Assert.AreEqual(TotalLength(a), TotalLength(b), 1e-4);
        }
    }

    // ---- Zero length, solid and fallbacks ---------------------------------------------------------------------------------

    [TestMethod]
    public void ZeroLengthSubpath_YieldsAPointDashWhenTheOffsetIsInsideADash()
    {
        var dot = new PathBuilder().MoveTo(new Vector2(5, 5)).LineTo(new Vector2(5, 5)).ToPath();

        List<Dash> inDash = Run(dot, [4f, 4f], 0f);
        Assert.AreEqual(1, inDash.Count);
        Assert.AreEqual(1, inDash[0].Run.Count);
        Assert.AreEqual(new Vector2(5, 5), inDash[0].Points[0]);
        Assert.IsTrue(inDash[0].Run.StartIsSubpathEnd);
        Assert.IsTrue(inDash[0].Run.EndIsSubpathEnd);

        Assert.AreEqual(0, Run(dot, [4f, 4f], 5f).Count);

        // A closed zero-length subpath is the same.
        var closedDot = new PathBuilder().MoveTo(new Vector2(5, 5)).Close().ToPath();
        Assert.AreEqual(1, Run(closedDot, [4f, 4f], 0f).Count);
    }

    [TestMethod]
    public void EmptyPattern_ReturnsEverySubpathSolid()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10))
            .MoveTo(new Vector2(20, 0)).LineTo(new Vector2(30, 0)).LineTo(new Vector2(30, 10)).Close()
            .ToPath();

        List<Dash> dashes = Run(path, ReadOnlySpan<float>.Empty, 0f);

        Assert.AreEqual(2, dashes.Count);
        Assert.AreEqual(3, dashes[0].Points.Length);
        Assert.IsFalse(dashes[0].Run.IsClosed);
        Assert.IsTrue(dashes[0].Run.StartIsSubpathEnd);
        Assert.IsTrue(dashes[0].Run.EndIsSubpathEnd);
        Assert.AreEqual(3, dashes[1].Points.Length);
        Assert.IsTrue(dashes[1].Run.IsClosed);
        Assert.IsFalse(dashes[1].Run.StartIsSubpathEnd);
    }

    [TestMethod]
    public void PatternFinerThanTheLimit_ReturnsTheSubpathSolid()
    {
        List<Dash> dashes = Run(Line(0, 0, 1000, 0), [0.0001f, 0.0001f], 0f);

        Assert.AreEqual(1, dashes.Count);
        Assert.AreEqual(2, dashes[0].Points.Length);
        Assert.AreEqual(1000f, dashes[0].Points[1].X);

        // A fine pattern within the limit still dashes.
        List<Dash> fine = Run(Line(0, 0, 100, 0), [0.1f, 0.1f], 0f);
        Assert.AreEqual(500, fine.Count);
    }

    [TestMethod]
    public void Curves_AreDashedAlongTheFlattenedCenterline()
    {
        var curve = new PathBuilder().MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(0, 50), new Vector2(100, 50), new Vector2(100, 0)).ToPath();
        float[] pattern = [8f, 4f];

        List<Dash> dashes = Run(curve, pattern, 3f);

        FlatPath flat = Flatten(curve);
        double length = ArcLength(flat.Points, closed: false);
        double expected = OnLength(length, pattern, 3.0);
        Assert.AreEqual(expected, TotalLength(dashes), 1e-2);
        Assert.IsTrue(dashes.Count > 10);
    }

    // ---- Validation -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void InvalidArguments_AreRejected()
    {
        Path line = Line(0, 0, 10, 0);
        var points = new ArrayBufferWriter<Vector2>();
        var runs = new ArrayBufferWriter<DashRun>();

        Assert.ThrowsExactly<ArgumentNullException>(() => Dasher.Dash(null!, [1f, 1f], 0f, Tolerance, points, runs));
        Assert.ThrowsExactly<ArgumentNullException>(() => Dasher.Dash(line, [1f, 1f], 0f, Tolerance, null!, runs));
        Assert.ThrowsExactly<ArgumentNullException>(() => Dasher.Dash(line, [1f, 1f], 0f, Tolerance, points, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Dasher.Dash(line, (StrokeStyle)null!, Tolerance, points, runs));

        ArgumentException odd = Assert.ThrowsExactly<ArgumentException>(() => Dasher.Dash(line, [1f, 1f, 1f], 0f, Tolerance, points, runs));
        StringAssert.Contains(odd.Message, "DashArray");
        ArgumentException zero = Assert.ThrowsExactly<ArgumentException>(() => Dasher.Dash(line, [1f, 0f], 0f, Tolerance, points, runs));
        StringAssert.Contains(zero.Message, "DashArray[1]");
        Assert.ThrowsExactly<ArgumentException>(() => Dasher.Dash(line, [1f, float.NaN], 0f, Tolerance, points, runs));
        ArgumentException offset = Assert.ThrowsExactly<ArgumentException>(() => Dasher.Dash(line, [1f, 1f], float.PositiveInfinity, Tolerance, points, runs));
        StringAssert.Contains(offset.Message, "DashOffset");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Dasher.Dash(line, [1f, 1f], 0f, 0f, points, runs));

        var badRange = new FlatSubpath(0, 5, false);
        Assert.ThrowsExactly<ArgumentException>(() => Dasher.Dash([new Vector2(0, 0)], [badRange], [1f, 1f], 0f, points, runs));
        Assert.ThrowsExactly<ArgumentException>(() => Dasher.Dash([new Vector2(0, 0)], [new FlatSubpath(0, 0, false)], [1f, 1f], 0f, points, runs));
    }

    [TestMethod]
    public void EmptyPath_ProducesNothing()
    {
        Assert.AreEqual(0, Run(Path.Empty, [1f, 1f], 0f).Count);
    }

    // ---- Determinism and allocation ---------------------------------------------------------------------------------------

    [TestMethod]
    public void Output_IsBitIdenticalAcrossCallsAndMatchesGoldenValues()
    {
        var curve = new PathBuilder().MoveTo(new Vector2(1.5f, 2.25f)).CubicTo(new Vector2(30, 80), new Vector2(70, -20), new Vector2(120, 40)).LineTo(new Vector2(130, 90)).Close().ToPath();

        List<Dash> first = Run(curve, [7.5f, 3.25f], 1.75f);
        List<Dash> second = Run(curve, [7.5f, 3.25f], 1.75f);

        Assert.AreEqual(first.Count, second.Count);
        for (int i = 0; i < first.Count; i++)
        {
            Assert.AreEqual(first[i].Run, second[i].Run);
            for (int j = 0; j < first[i].Points.Length; j++)
            {
                Assert.AreEqual(BitConverter.SingleToInt32Bits(first[i].Points[j].X), BitConverter.SingleToInt32Bits(second[i].Points[j].X));
                Assert.AreEqual(BitConverter.SingleToInt32Bits(first[i].Points[j].Y), BitConverter.SingleToInt32Bits(second[i].Points[j].Y));
            }
        }

        // The straight cases have exact answers, which fixes the arithmetic: a dash end on an axis-aligned segment is
        // start + length exactly.
        List<Dash> exact = Run(Line(0.25f, 0.5f, 64.25f, 0.5f), [8f, 4f], 1f);
        Assert.AreEqual(new Vector2(0.25f, 0.5f), exact[0].Points[0]);
        Assert.AreEqual(new Vector2(7.25f, 0.5f), exact[0].Points[1]);
        Assert.AreEqual(new Vector2(11.25f, 0.5f), exact[1].Points[0]);
        Assert.AreEqual(new Vector2(19.25f, 0.5f), exact[1].Points[1]);
    }

    [TestMethod]
    public void Dash_AllocatesNothingAfterWarmUp()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(0, 50), new Vector2(100, 50), new Vector2(100, 0)).LineTo(new Vector2(50, -40)).Close()
            .MoveTo(new Vector2(0, 100)).LineTo(new Vector2(200, 100))
            .ToPath();
        var points = new ArrayBufferWriter<Vector2>(4096);
        var runs = new ArrayBufferWriter<DashRun>(256);
        ReadOnlySpan<float> pattern = [6f, 3f, 2f, 3f];

        for (int i = 0; i < 5; i++)
        {
            points.ResetWrittenCount();
            runs.ResetWrittenCount();
            Dasher.Dash(path, pattern, 2f, Tolerance, points, runs);
        }

        // The runtime itself allocates once on the thread now and then, for example when it compiles a method again. What the dasher allocates is there in every round.
        long allocated = long.MaxValue;
        for (int round = 0; round < 3; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                points.ResetWrittenCount();
                runs.ResetWrittenCount();
                Dasher.Dash(path, pattern, 2f, Tolerance, points, runs);
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.AreEqual(0L, allocated);
        Assert.IsTrue(runs.WrittenCount > 10);
    }

    // ---- Property tests against an independent arc-length reference --------------------------------------------------------

    [TestMethod]
    public void RandomPolylines_MatchTheArcLengthReference()
    {
        var random = new Random(2703);
        int checkedClosed = 0;
        int checkedMerged = 0;
        for (int iteration = 0; iteration < 1500; iteration++)
        {
            int count = random.Next(2, 9);
            var points = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                do
                {
                    points[i] = new Vector2(Quantize(random, 100f), Quantize(random, 100f));
                }
                while ((i > 0 && points[i] == points[i - 1]) || (i == count - 1 && points[i] == points[0]));
            }

            bool closed = random.Next(2) == 0 && count >= 3;
            float[] pattern = RandomPattern(random);
            float offset = (float)((random.NextDouble() * 200.0) - 100.0);

            var flatPoints = new ArrayBufferWriter<Vector2>();
            var flatSubpaths = new ArrayBufferWriter<FlatSubpath>();
            flatPoints.Write(points);
            flatSubpaths.Write([new FlatSubpath(0, count, closed)]);

            var outPoints = new ArrayBufferWriter<Vector2>();
            var outRuns = new ArrayBufferWriter<DashRun>();
            Dasher.Dash(flatPoints.WrittenSpan, flatSubpaths.WrittenSpan, pattern, offset, outPoints, outRuns);
            List<Dash> actual = Collect(outPoints, outRuns);

            List<RefDash> expected = ReferenceDashes(points, closed, pattern, offset);
            AssertMatchesReference(expected, actual, $"iteration {iteration}");

            if (closed)
            {
                checkedClosed++;
                if (expected.Count > 0 && expected[^1].Merged)
                {
                    checkedMerged++;
                }
            }
        }

        // The property run must have exercised closed subpaths and the merge of the last dash into the first.
        Assert.IsTrue(checkedClosed > 300, $"closed cases: {checkedClosed}");
        Assert.IsTrue(checkedMerged > 30, $"merged cases: {checkedMerged}");
    }

    [TestMethod]
    public void RandomCurvedPaths_SumToTheReferenceDashLength()
    {
        var random = new Random(2704);
        for (int iteration = 0; iteration < 300; iteration++)
        {
            var builder = new PathBuilder();
            int subpaths = random.Next(1, 4);
            for (int s = 0; s < subpaths; s++)
            {
                builder.MoveTo(RandomPoint(random, 80f));
                int segments = random.Next(1, 5);
                for (int i = 0; i < segments; i++)
                {
                    switch (random.Next(3))
                    {
                        case 0:
                            builder.LineTo(RandomPoint(random, 80f));
                            break;
                        case 1:
                            builder.QuadTo(RandomPoint(random, 80f), RandomPoint(random, 80f));
                            break;
                        default:
                            builder.CubicTo(RandomPoint(random, 80f), RandomPoint(random, 80f), RandomPoint(random, 80f));
                            break;
                    }
                }

                if (random.Next(2) == 0)
                {
                    builder.Close();
                }
            }

            var path = builder.ToPath();
            float[] pattern = RandomPattern(random);
            float offset = (float)((random.NextDouble() * 60.0) - 30.0);

            List<Dash> dashes = Run(path, pattern, offset);

            FlatPath flat = Flatten(path);
            double expected = 0;
            foreach (FlatSubpath sub in flat.Subpaths)
            {
                var pts = new Vector2[sub.Count];
                Array.Copy(flat.Points, sub.Start, pts, 0, sub.Count);
                expected += OnLength(ArcLength(pts, sub.IsClosed), pattern, offset);
            }

            Assert.AreEqual(expected, TotalLength(dashes), 1e-2 + (expected * 1e-6), $"iteration {iteration}");

            // Every dash point lies on the flattened centerline.
            foreach (Dash dash in dashes)
            {
                foreach (Vector2 point in dash.Points)
                {
                    Assert.IsTrue(DistanceToFlat(flat, point) < 1e-3, $"iteration {iteration}: {point}");
                }
            }
        }
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------

    private sealed record Dash(DashRun Run, Vector2[] Points);

    private sealed record FlatPath(Vector2[] Points, FlatSubpath[] Subpaths);

    private sealed record RefDash(Vector2[] Points, bool StartIsEnd, bool EndIsEnd, bool Closed, bool Merged);

    private static Path Line(float x0, float y0, float x1, float y1)
    {
        return new PathBuilder().MoveTo(new Vector2(x0, y0)).LineTo(new Vector2(x1, y1)).ToPath();
    }

    private static Path Square()
    {
        return new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10)).LineTo(new Vector2(0, 10)).Close().ToPath();
    }

    private static List<Dash> Run(Path path, ReadOnlySpan<float> pattern, float offset)
    {
        var points = new ArrayBufferWriter<Vector2>();
        var runs = new ArrayBufferWriter<DashRun>();
        Dasher.Dash(path, pattern, offset, Tolerance, points, runs);
        return Collect(points, runs);
    }

    private static List<Dash> Collect(ArrayBufferWriter<Vector2> points, ArrayBufferWriter<DashRun> runs)
    {
        var result = new List<Dash>();
        int expectedStart = 0;
        foreach (DashRun run in runs.WrittenSpan)
        {
            // Runs follow each other in the point buffer without gaps or overlap.
            Assert.AreEqual(expectedStart, run.Start);
            result.Add(new Dash(run, points.WrittenSpan.Slice(run.Start, run.Count).ToArray()));
            expectedStart += run.Count;
        }

        Assert.AreEqual(expectedStart, points.WrittenCount);
        return result;
    }

    private static void AssertSame(List<Dash> expected, List<Dash> actual)
    {
        Assert.AreEqual(expected.Count, actual.Count);
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.AreEqual(expected[i].Run.IsClosed, actual[i].Run.IsClosed);
            Assert.AreEqual(expected[i].Run.StartIsSubpathEnd, actual[i].Run.StartIsSubpathEnd);
            Assert.AreEqual(expected[i].Run.EndIsSubpathEnd, actual[i].Run.EndIsSubpathEnd);
            Assert.AreEqual(expected[i].Points.Length, actual[i].Points.Length);
            for (int j = 0; j < expected[i].Points.Length; j++)
            {
                Assert.AreEqual(expected[i].Points[j].X, actual[i].Points[j].X, 1e-4f);
                Assert.AreEqual(expected[i].Points[j].Y, actual[i].Points[j].Y, 1e-4f);
            }
        }
    }

    private static double PolylineLength(Vector2[] points)
    {
        return ArcLength(points, closed: false);
    }

    private static double TotalLength(List<Dash> dashes)
    {
        double sum = 0;
        foreach (Dash dash in dashes)
        {
            sum += ArcLength(dash.Points, dash.Run.IsClosed);
        }

        return sum;
    }

    private static double ArcLength(Vector2[] points, bool closed)
    {
        double sum = 0;
        for (int i = 0; i + 1 < points.Length; i++)
        {
            sum += Distance(points[i], points[i + 1]);
        }

        if (closed && points.Length > 1)
        {
            sum += Distance(points[^1], points[0]);
        }

        return sum;
    }

    private static double Distance(Vector2 a, Vector2 b)
    {
        double dx = (double)b.X - a.X;
        double dy = (double)b.Y - a.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static FlatPath Flatten(Path path)
    {
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, Tolerance, points, subpaths);
        return new FlatPath(points.WrittenSpan.ToArray(), subpaths.WrittenSpan.ToArray());
    }

    private static double DistanceToFlat(FlatPath flat, Vector2 point)
    {
        double best = double.MaxValue;
        foreach (FlatSubpath sub in flat.Subpaths)
        {
            for (int i = 0; i < sub.Count; i++)
            {
                Vector2 a = flat.Points[sub.Start + i];
                Vector2 b;
                if (i + 1 < sub.Count)
                {
                    b = flat.Points[sub.Start + i + 1];
                }
                else if (sub.IsClosed)
                {
                    b = flat.Points[sub.Start];
                }
                else
                {
                    b = a;
                }

                best = Math.Min(best, DistanceToSegment(point, a, b));
            }
        }

        return best;
    }

    private static double DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        double dx = (double)b.X - a.X;
        double dy = (double)b.Y - a.Y;
        double lengthSquared = (dx * dx) + (dy * dy);
        double t = lengthSquared == 0 ? 0 : Math.Clamp((((p.X - (double)a.X) * dx) + ((p.Y - (double)a.Y) * dy)) / lengthSquared, 0, 1);
        double ex = p.X - (a.X + (t * dx));
        double ey = p.Y - (a.Y + (t * dy));
        return Math.Sqrt((ex * ex) + (ey * ey));
    }

    private static Vector2 RandomPoint(Random random, float range)
    {
        return new Vector2(Quantize(random, range), Quantize(random, range));
    }

    private static float Quantize(Random random, float range)
    {
        return (float)(Math.Round(((random.NextDouble() * 2.0) - 1.0) * range * 16.0) / 16.0);
    }

    private static float[] RandomPattern(Random random)
    {
        int pairs = random.Next(1, 4);
        float[] pattern = new float[pairs * 2];
        for (int i = 0; i < pattern.Length; i++)
        {
            pattern[i] = (float)(Math.Round((0.5 + (random.NextDouble() * 25.0)) * 8.0) / 8.0);
        }

        return pattern;
    }

    // The total length of the "on" intervals of the pattern within [0, length], by walking whole periods.
    private static double OnLength(double length, float[] pattern, double offset)
    {
        double total = 0;
        foreach ((double start, double end) in OnIntervals(length, pattern, offset))
        {
            total += Math.Min(end, length) - Math.Max(start, 0);
        }

        return total;
    }

    // The "on" intervals of the pattern (unclipped) that intersect [0, length].
    private static List<(double Start, double End)> OnIntervals(double length, float[] pattern, double offset)
    {
        double period = 0;
        foreach (float entry in pattern)
        {
            period += entry;
        }

        double phase = offset - (Math.Floor(offset / period) * period);
        var intervals = new List<(double, double)>();
        for (long m = 0; (m * period) - phase < length; m++)
        {
            double position = (m * period) - phase;
            for (int j = 0; j < pattern.Length; j++)
            {
                double end = position + pattern[j];
                if ((j & 1) == 0 && end > 0 && position < length)
                {
                    intervals.Add((position, end));
                }

                position = end;
            }
        }

        return intervals;
    }

    private static List<RefDash> ReferenceDashes(Vector2[] points, bool closed, float[] pattern, float offset)
    {
        int n = points.Length;
        int edges = closed ? n : n - 1;
        double[] cumulative = new double[edges + 1];
        for (int i = 0; i < edges; i++)
        {
            cumulative[i + 1] = cumulative[i] + Distance(points[i], points[(i + 1) % n]);
        }

        double length = cumulative[edges];
        List<(double Start, double End)> intervals = OnIntervals(length, pattern, offset);

        var result = new List<RefDash>();
        if (intervals.Count == 0)
        {
            return result;
        }

        bool startsOn = intervals[0].Start <= 0;
        bool endsOn = intervals[^1].End > length;
        bool single = intervals.Count == 1 && startsOn && endsOn;
        if (closed && single)
        {
            result.Add(new RefDash(points, false, false, true, false));
            return result;
        }

        bool merge = closed && startsOn && endsOn;
        for (int i = 0; i < intervals.Count; i++)
        {
            if (merge && i == 0)
            {
                continue;
            }

            (double start, double end) = intervals[i];
            double clippedStart = Math.Max(start, 0);
            double clippedEnd = Math.Min(end, length);
            List<Vector2> dash = DashPoints(points, closed, cumulative, clippedStart, clippedEnd);
            bool startIsEnd = !closed && start <= 0;
            bool endIsEnd = !closed && end >= length;
            bool merged = false;
            if (merge && i == intervals.Count - 1)
            {
                // The last dash continues into the first, which starts at 0 and ends at intervals[0].End.
                List<Vector2> head = DashPoints(points, closed, cumulative, 0, Math.Min(intervals[0].End, length));
                dash.AddRange(head.GetRange(1, head.Count - 1));
                startIsEnd = false;
                endIsEnd = false;
                merged = true;
            }

            result.Add(new RefDash(dash.ToArray(), startIsEnd, endIsEnd, false, merged));
        }

        return result;
    }

    private static List<Vector2> DashPoints(Vector2[] points, bool closed, double[] cumulative, double start, double end)
    {
        int n = points.Length;
        int edges = cumulative.Length - 1;
        var result = new List<Vector2> { PointAt(points, closed, cumulative, start) };
        for (int i = 1; i <= edges; i++)
        {
            if (cumulative[i] > start && cumulative[i] < end)
            {
                result.Add(points[i % n]);
            }
        }

        result.Add(PointAt(points, closed, cumulative, end));
        return result;
    }

    private static Vector2 PointAt(Vector2[] points, bool closed, double[] cumulative, double s)
    {
        int n = points.Length;
        int edges = cumulative.Length - 1;
        int edge = 0;
        while (edge < edges - 1 && cumulative[edge + 1] < s)
        {
            edge++;
        }

        Vector2 a = points[edge];
        Vector2 b = points[(edge + 1) % n];
        double span = cumulative[edge + 1] - cumulative[edge];
        double u = span == 0 ? 0 : (s - cumulative[edge]) / span;
        return new Vector2((float)(a.X + (u * ((double)b.X - a.X))), (float)(a.Y + (u * ((double)b.Y - a.Y))));
    }

    private static void AssertMatchesReference(List<RefDash> expected, List<Dash> actual, string context)
    {
        Assert.AreEqual(expected.Count, actual.Count, context);
        for (int i = 0; i < expected.Count; i++)
        {
            RefDash e = expected[i];
            Dash a = actual[i];
            Assert.AreEqual(e.Closed, a.Run.IsClosed, context);
            Assert.AreEqual(e.StartIsEnd, a.Run.StartIsSubpathEnd, context);
            Assert.AreEqual(e.EndIsEnd, a.Run.EndIsSubpathEnd, context);
            Assert.AreEqual(e.Points.Length, a.Points.Length, context);
            for (int j = 0; j < e.Points.Length; j++)
            {
                Assert.AreEqual(e.Points[j].X, a.Points[j].X, 2e-3f, context);
                Assert.AreEqual(e.Points[j].Y, a.Points[j].Y, 2e-3f, context);
            }
        }
    }
}
