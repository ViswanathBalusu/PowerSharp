// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Tests that geometry evaluation runs in time linear in the number of guides and path commands and does not recurse (T09.17.04, FR-SHP-308, TR-SHP-011): geometry with 1,000 and with 100,000 path commands, and
/// with 1,000 and with 100,000 guides that each name the one before it, is evaluated, and the work is compared, not the clock alone. The work is what the evaluation produced (every segment of the path, the value of
/// the last guide, which is only right when every guide before it was evaluated), the bytes it allocated (which do not depend on the load of the machine) and the ratio of the shortest times of repeated runs, with a
/// margin of ten between the ratio of a linear algorithm (100) and the limit, and one of ten again to a quadratic one (10,000): a loaded machine slows the runs of both sizes, and the shortest time of each is the one
/// that load disturbed least. The chain of 100,000 guides is also the proof that evaluation does not recurse: a recursive evaluation of it would overflow the stack.
/// </summary>
[TestClass]
[DoNotParallelize] // It measures time: the tests of other classes must not take the processors meanwhile.
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-308")]
[Requirement("TR-SHP-011")]
public sealed class LinearTimeTests
{
    private const int Small = 1_000;
    private const int Large = 100_000;

    // 100 times the work: a linear algorithm takes about 100 times as long and allocates about 100 times as much. The limits leave room for the constant parts and for the noise of a machine under load,
    // and are far from the 10,000 of a quadratic algorithm.
    private const double MaxTimeRatio = 1_000.0;
    private const double MaxAllocationRatio = 250.0;

    private static readonly ResourceLimits s_limits = new() { MaxGeometryGuides = 10_000_000, MaxGeometryPathCommands = 10_000_000 };

    private static GeometryGuide Gd(string name, string formula)
    {
        return new GeometryGuide(name, GuideFormula.Parse(formula, name));
    }

    // A path of the given number of commands: a move, lines and curves in turn that name guides and built-in guides, and a close. Every command makes one segment.
    private static CustomGeometry Commands(int count)
    {
        var commands = new List<PathCommand>(count) { new MoveToCommand(new GeometryPoint(GeometryValue.Of(0), GeometryValue.Guide("hd2"))) };
        for (int i = 1; i < count - 1; i++)
        {
            var a = new GeometryPoint(GeometryValue.Of(i), GeometryValue.Guide("x1"));
            var b = new GeometryPoint(GeometryValue.Guide("wd2"), GeometryValue.Of(-i));
            var c = new GeometryPoint(GeometryValue.Guide("r"), GeometryValue.Guide("b"));
            commands.Add((i % 3) switch
            {
                0 => new LineToCommand(a),
                1 => new QuadraticBezierToCommand(a, b),
                _ => new CubicBezierToCommand(a, b, c),
            });
        }

        commands.Add(new CloseCommand());
        return new CustomGeometry([], [Gd("x1", "*/ w 1 4")], [], [], null, [new GeometryPath(1000, 1000, PathFillMode.Normal, true, true, commands)]);
    }

    // A chain of guides in which each names the one before it, and a path through the last: g1 is 1, g2 is 2 and so on, so that the last is the count when every guide was evaluated in order.
    private static CustomGeometry Chain(int count)
    {
        var guides = new List<GeometryGuide>(count) { Gd("g1", "val 1") };
        for (int i = 2; i <= count; i++)
        {
            guides.Add(Gd("g" + i.ToString(CultureInfo.InvariantCulture), "+- g" + (i - 1).ToString(CultureInfo.InvariantCulture) + " 1 0"));
        }

        var last = GeometryValue.Guide("g" + count.ToString(CultureInfo.InvariantCulture));
        return new CustomGeometry([], guides, [], [], null, [new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(new GeometryPoint(last, last)), new LineToCommand(new GeometryPoint(last, GeometryValue.Of(0)))])]);
    }

    private static EvaluatedGeometry Evaluate(CustomGeometry geometry)
    {
        return GeometryEvaluator.EvaluateGeometry(geometry, new Length(914400), new Length(457200), new GeometryEvaluationContext(null, limits: s_limits));
    }

    // The shortest time of one evaluation of a geometry that was made for the run, over several runs, and the bytes that one allocated. The compile of the guides is part of the first evaluation of a geometry, so
    // every run has a geometry of its own, made before the clock starts.
    private static (double Seconds, long Bytes) Measure(Func<CustomGeometry> make, int samples, int repeat)
    {
        _ = Evaluate(make());
        double best = double.MaxValue;
        long bytes = 0;
        for (int sample = 0; sample < samples; sample++)
        {
            var geometries = new CustomGeometry[repeat];
            for (int i = 0; i < repeat; i++)
            {
                geometries[i] = make();
            }

            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < repeat; i++)
            {
                _ = Evaluate(geometries[i]);
            }

            double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds / repeat;
            bytes = (GC.GetAllocatedBytesForCurrentThread() - allocatedBefore) / repeat;
            best = Math.Min(best, seconds);
        }

        return (best, bytes);
    }

    private static void AssertLinear(Func<int, CustomGeometry> make, string what)
    {
        (double smallSeconds, long smallBytes) = Measure(() => make(Small), samples: 12, repeat: 20);
        (double largeSeconds, long largeBytes) = Measure(() => make(Large), samples: 5, repeat: 1);

        double timeRatio = largeSeconds / smallSeconds;
        double allocationRatio = (double)largeBytes / smallBytes;
        Assert.IsLessThan(MaxAllocationRatio, allocationRatio, $"{what}: {Large} took {largeBytes} bytes and {Small} took {smallBytes}, a ratio of {allocationRatio:F1} for 100 times the work.");
        Assert.IsLessThan(MaxTimeRatio, timeRatio, $"{what}: {Large} took {largeSeconds * 1000:F2} ms and {Small} took {smallSeconds * 1000:F3} ms (shortest of repeated runs), a ratio of {timeRatio:F1} for 100 times the work.");
    }

    [TestMethod]
    public void PathCommands_EachMakeOneSegment_AtBothSizes()
    {
        foreach (int count in new[] { Small, Large })
        {
            EvaluatedGeometry evaluated = Evaluate(Commands(count));

            Assert.HasCount(1, evaluated.Paths);
            Assert.HasCount(count, evaluated.Paths[0].Segments);
            Assert.AreEqual(SegmentKind.MoveTo, evaluated.Paths[0].Segments[0].Kind);
            Assert.AreEqual(SegmentKind.Close, evaluated.Paths[0].Segments[count - 1].Kind);
        }
    }

    [TestMethod]
    public void PathCommands_TakeLinearTimeAndMemory()
    {
        AssertLinear(Commands, "Path commands");
    }

    [TestMethod]
    public void GuidesThatNameTheOneBefore_AreAllEvaluatedAtBothSizes_WithoutRecursion()
    {
        foreach (int count in new[] { Small, Large })
        {
            EvaluatedGeometry evaluated = Evaluate(Chain(count));

            // g1 is 1 and each guide adds 1 to the one before it, so the last guide is the count only when every guide was evaluated, in order.
            Assert.AreEqual((double)count, evaluated.GetGuide("g" + count.ToString(CultureInfo.InvariantCulture)));
            Assert.HasCount(1, evaluated.Paths);
            Assert.AreEqual((double)count, evaluated.Paths[0].Segments[0].X1);
        }
    }

    [TestMethod]
    public void Guides_TakeLinearTimeAndMemory()
    {
        AssertLinear(Chain, "Guides");
    }

    [TestMethod]
    public void GeometryOverTheDefaultLimit_IsNotEvaluated_SoTheWorkIsBounded()
    {
        // With the default limits (10,000 guides), the chain of 100,000 is not evaluated at all: every guide is 0, the geometry is empty (FR-SHP-303), and the time is that of building the answer, not of evaluating.
        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(Chain(Large), new Length(914400), new Length(457200));

        Assert.IsEmpty(evaluated.Paths);
        Assert.AreEqual(0.0, evaluated.GetGuide("g" + Large.ToString(CultureInfo.InvariantCulture)));
    }
}
