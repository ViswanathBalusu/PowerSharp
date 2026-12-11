// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Performance;

// NFR-DLS-003: flattening, stroking and dashing allocate no managed memory per call beyond their outputs when the caller supplies
// the buffers. Each test warms the code up (JIT, tiering, the thread-local scratch buffers and the caller's buffers all reach their
// final size), then counts the bytes that the current thread allocates over several rounds of calls and requires that the best round
// allocates nothing. A call that allocates does so in every round, so the minimum cannot hide it; a one-off allocation of the runtime
// (a tier-up, a lazily bound stub) that lands in one round does not fail the test. The count is per thread, so other tests cannot
// add to it, but the tests of the class still run one after another ([DoNotParallelize]) so that a loaded machine cannot starve
// the tiering of the code under test while a measurement runs.
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-DLS-003")]
public sealed class GeometryAllocationTests
{
    private const int SegmentCount = 200;
    private const int WarmUpCalls = 400;
    private const int Rounds = 5;
    private const int CallsPerRound = 20;
    private const float Tolerance = 0.1f;

    // The same stroke styles as the real slides use: a solid line, and dashes with and without caps on every dash.
    private static readonly float[] s_dashes = [9f, 4f, 3f, 4f];

    // ------------------------------------------------------------------ flattening

    [TestMethod]
    public void Flatten_OfA200SegmentPath_AllocatesNothingPerCall()
    {
        Path path = MixedPath();
        var points = new ArrayBufferWriter<Vector2>(1 << 14);
        var subpaths = new ArrayBufferWriter<FlatSubpath>(16);

        long allocated = SteadyStateAllocation(() =>
        {
            points.ResetWrittenCount();
            subpaths.ResetWrittenCount();
            Flattener.Flatten(path, Tolerance, points, subpaths);
        });

        Assert.AreEqual(0L, allocated, $"Flattening allocated {allocated} bytes in {CallsPerRound} calls.");
        Assert.IsGreaterThan(SegmentCount, points.WrittenCount, "The path must really have been flattened.");
    }

    [TestMethod]
    public void Flatten_WithATransform_AllocatesNothingPerCall()
    {
        Path path = MixedPath();
        Matrix3x2 matrix = new(1.5f, 0.25f, -0.25f, 1.5f, 10f, 20f);
        var points = new ArrayBufferWriter<Vector2>(1 << 14);
        var subpaths = new ArrayBufferWriter<FlatSubpath>(16);

        long allocated = SteadyStateAllocation(() =>
        {
            points.ResetWrittenCount();
            subpaths.ResetWrittenCount();
            Flattener.Flatten(path, matrix, Tolerance, points, subpaths);
        });

        Assert.AreEqual(0L, allocated, $"Flattening with a transform allocated {allocated} bytes in {CallsPerRound} calls.");
    }

    // ------------------------------------------------------------------ stroking

    [TestMethod]
    [DataRow(StrokeJoin.Miter, StrokeCap.Flat)]
    [DataRow(StrokeJoin.Round, StrokeCap.Round)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Square)]
    public void Stroke_OfA200SegmentPath_AllocatesNothingPerCall(StrokeJoin join, StrokeCap cap)
    {
        Path path = ZigzagPath();
        var style = new StrokeStyle(3f, cap, join);
        var points = new ArrayBufferWriter<Vector2>(1 << 16);
        var contours = new ArrayBufferWriter<FlatSubpath>(64);

        long allocated = SteadyStateAllocation(() =>
        {
            points.ResetWrittenCount();
            contours.ResetWrittenCount();
            Stroker.Stroke(path, style, Matrix3x2.Identity, Tolerance, points, contours);
        });

        Assert.AreEqual(0L, allocated, $"Stroking ({join}, {cap}) allocated {allocated} bytes in {CallsPerRound} calls.");
        Assert.IsGreaterThan(0, contours.WrittenCount, "The path must really have been stroked.");
    }

    [TestMethod]
    public void Stroke_OfACurvedPathUnderATransform_AllocatesNothingPerCall()
    {
        Path path = MixedPath();
        var style = new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Round);
        Matrix3x2 matrix = new(0.5f, 0f, 0f, 0.5f, 5f, 5f);
        var points = new ArrayBufferWriter<Vector2>(1 << 16);
        var contours = new ArrayBufferWriter<FlatSubpath>(64);

        long allocated = SteadyStateAllocation(() =>
        {
            points.ResetWrittenCount();
            contours.ResetWrittenCount();
            Stroker.Stroke(path, style, matrix, Tolerance, points, contours);
        });

        Assert.AreEqual(0L, allocated, $"Stroking a curved path allocated {allocated} bytes in {CallsPerRound} calls.");
    }

    // ------------------------------------------------------------------ dashing

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Dash_OfA200SegmentPath_AllocatesNothingPerCall(bool capsOnDashes)
    {
        Path path = MixedPath();
        var style = new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Round, StrokeStyle.DefaultMiterLimit, s_dashes, 2.5f, capsOnDashes);
        var points = new ArrayBufferWriter<Vector2>(1 << 16);
        var dashes = new ArrayBufferWriter<DashRun>(1 << 12);

        long allocated = SteadyStateAllocation(() =>
        {
            points.ResetWrittenCount();
            dashes.ResetWrittenCount();
            Dasher.Dash(path, style, Tolerance, points, dashes);
        });

        Assert.AreEqual(0L, allocated, $"Dashing allocated {allocated} bytes in {CallsPerRound} calls.");
        Assert.IsGreaterThan(SegmentCount / 4, dashes.WrittenCount, "The path must really have been cut into dashes.");
    }

    [TestMethod]
    public void Dash_OfAlreadyFlattenedPoints_AllocatesNothingPerCall()
    {
        Path path = MixedPath();
        var flat = new ArrayBufferWriter<Vector2>(1 << 14);
        var subpaths = new ArrayBufferWriter<FlatSubpath>(16);
        Flattener.Flatten(path, Tolerance, flat, subpaths);
        var points = new ArrayBufferWriter<Vector2>(1 << 16);
        var dashes = new ArrayBufferWriter<DashRun>(1 << 12);

        long allocated = SteadyStateAllocation(() =>
        {
            points.ResetWrittenCount();
            dashes.ResetWrittenCount();
            Dasher.Dash(flat.WrittenSpan, subpaths.WrittenSpan, s_dashes, -3f, points, dashes);
        });

        Assert.AreEqual(0L, allocated, $"Dashing flattened points allocated {allocated} bytes in {CallsPerRound} calls.");
    }

    [TestMethod]
    public void StrokeOfADashedStyle_AllocatesNothingPerCall()
    {
        Path path = ZigzagPath();
        var style = new StrokeStyle(2.5f, StrokeCap.Flat, StrokeJoin.Miter, StrokeStyle.DefaultMiterLimit, s_dashes, 1f, true);
        var points = new ArrayBufferWriter<Vector2>(1 << 16);
        var contours = new ArrayBufferWriter<FlatSubpath>(1 << 10);

        long allocated = SteadyStateAllocation(() =>
        {
            points.ResetWrittenCount();
            contours.ResetWrittenCount();
            Stroker.Stroke(path, style, Matrix3x2.Identity, Tolerance, points, contours);
        });

        Assert.AreEqual(0L, allocated, $"Stroking a dashed style allocated {allocated} bytes in {CallsPerRound} calls.");
        Assert.IsGreaterThan(SegmentCount / 4, contours.WrittenCount, "A dashed stroke must have one contour per dash.");
    }

    // ------------------------------------------------------------------ the measurement itself

    [TestMethod]
    public void Measurement_SeesTheOutputThatTheOverloadsWithoutBuffersAllocate()
    {
        // A control for the harness: the overload that returns a Path allocates the path, so the measurement must report bytes.
        Path path = ZigzagPath();
        var style = new StrokeStyle(3f, StrokeCap.Round, StrokeJoin.Round);

        long allocated = SteadyStateAllocation(() => Stroker.Stroke(path, style, Tolerance));

        Assert.IsGreaterThan(0L, allocated, "The stroke that returns a path allocates its result, so a measurement that reports 0 is broken.");
    }

    // The bytes that the current thread allocates over CallsPerRound calls, in the best of Rounds rounds, after WarmUpCalls calls.
    private static long SteadyStateAllocation(Action call)
    {
        for (int i = 0; i < WarmUpCalls; i++)
        {
            call();
        }

        long best = long.MaxValue;
        for (int round = 0; round < Rounds; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < CallsPerRound; i++)
            {
                call();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            best = Math.Min(best, allocated);
        }

        return best;
    }

    // One open subpath of 200 segments: lines and cubic curves alternate, with coordinates from integer arithmetic.
    private static Path MixedPath()
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(0f, 50f));
        float x = 0f;
        for (int i = 0; i < SegmentCount; i++)
        {
            float y = 20f + ((i * 37) % 60);
            if ((i & 1) == 0)
            {
                x += 6f;
                builder.LineTo(new Vector2(x, y));
            }
            else
            {
                builder.CubicTo(new Vector2(x + 2f, y + 15f), new Vector2(x + 4f, y - 15f), new Vector2(x + 6f, y));
                x += 6f;
            }
        }

        var path = builder.ToPath();
        Assert.AreEqual(SegmentCount, CountSegments(path));
        return path;
    }

    // 200 straight segments with sharp turns, so that every join type has work to do.
    private static Path ZigzagPath()
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(0f, 0f));
        for (int i = 0; i < SegmentCount; i++)
        {
            float y = (i & 1) == 0 ? 80f : 5f;
            builder.LineTo(new Vector2((i + 1) * 4f, y));
        }

        return builder.ToPath();
    }

    private static int CountSegments(Path path)
    {
        int segments = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            if (verb is PathVerb.LineTo or PathVerb.QuadTo or PathVerb.CubicTo)
            {
                segments++;
            }
        }

        return segments;
    }
}
