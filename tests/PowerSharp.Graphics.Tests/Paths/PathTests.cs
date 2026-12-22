// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-020")]
[Requirement("IR-DLS-001")]
[Requirement("IR-DLS-006")]
public sealed class PathTests
{
    private static readonly Vector2 s_a = new(0f, 0f);
    private static readonly Vector2 s_b = new(10f, 0f);
    private static readonly Vector2 s_c = new(10f, 10f);
    private static readonly Vector2 s_d = new(0f, 10f);
    private static readonly bool[] s_closedFlags = [true, false, true];

    private static Path ThreeSubpaths()
    {
        return new PathBuilder()
            .MoveTo(s_a).LineTo(s_b).LineTo(s_c).Close()   // closed triangle
            .LineTo(s_d)                                     // implicit MoveTo at s_a, open
            .MoveTo(s_c).QuadTo(s_b, s_a).CubicTo(s_b, s_c, s_d).Close()
            .ToPath();
    }

    [TestMethod]
    public void EnumerateSubpaths_SplitsAtEveryMoveTo()
    {
        Path path = ThreeSubpaths();
        var verbs = new List<PathVerb[]>();
        var points = new List<Vector2[]>();
        var starts = new List<Vector2>();
        var closed = new List<bool>();
        var indices = new List<(int Verb, int Point)>();

        foreach (Subpath subpath in path.EnumerateSubpaths())
        {
            verbs.Add(subpath.Verbs.ToArray());
            points.Add(subpath.Points.ToArray());
            starts.Add(subpath.StartPoint);
            closed.Add(subpath.IsClosed);
            indices.Add((subpath.VerbIndex, subpath.PointIndex));
        }

        Assert.AreEqual(3, path.SubpathCount);
        Assert.HasCount(3, verbs);
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.LineTo, PathVerb.Close }, verbs[0]);
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo }, verbs[1]);
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.QuadTo, PathVerb.CubicTo, PathVerb.Close }, verbs[2]);
        CollectionAssert.AreEqual(new[] { s_a, s_b, s_c }, points[0]);
        CollectionAssert.AreEqual(new[] { s_a, s_d }, points[1]);
        CollectionAssert.AreEqual(new[] { s_c, s_b, s_a, s_b, s_c, s_d }, points[2]);
        CollectionAssert.AreEqual(new[] { s_a, s_a, s_c }, starts);
        CollectionAssert.AreEqual(s_closedFlags, closed);
        CollectionAssert.AreEqual(new[] { (0, 0), (4, 3), (6, 5) }, indices);
    }

    [TestMethod]
    public void EnumerateSubpaths_OfTheEmptyPath_YieldsNothing()
    {
        int count = 0;
        foreach (Subpath subpath in Path.Empty.EnumerateSubpaths())
        {
            count += subpath.Verbs.Length;
        }

        Assert.AreEqual(0, count);
        Assert.IsFalse(default(Subpath).IsClosed);
    }

    [TestMethod]
    public void EnumerateSubpaths_DoesNotAllocate()
    {
        Path path = ThreeSubpaths();
        int sum = CountSubpathVerbs(path);

        long before = GC.GetAllocatedBytesForCurrentThread();
        sum += CountSubpathVerbs(path);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.AreEqual(0L, after - before);
        Assert.AreEqual(2 * path.VerbCount, sum);
    }

    [TestMethod]
    public void Types_AreImmutable()
    {
        ImmutabilityAssert.IsImmutable(typeof(Path));
        ImmutabilityAssert.IsImmutable(typeof(StrokeStyle));
        ImmutabilityAssert.IsImmutable(typeof(Subpath));
        ImmutabilityAssert.IsImmutable(typeof(PathVerb));
        ImmutabilityAssert.IsImmutable(typeof(StrokeCap));
        ImmutabilityAssert.IsImmutable(typeof(StrokeJoin));
        Assert.IsTrue(typeof(Path).IsSealed);
        Assert.IsTrue(typeof(StrokeStyle).IsSealed);
        Assert.IsEmpty(typeof(Path).GetConstructors());
    }

    [TestMethod]
    public void BoundsSlot_ComputesOnceAndReturnsTheCachedValue()
    {
        Path path = ThreeSubpaths();
        int calls = 0;
        var expected = new RectangleF(0f, 0f, 10f, 10f);

        RectangleF first = path.GetOrComputeBounds(p =>
        {
            calls++;
            return expected;
        });
        RectangleF second = path.GetOrComputeBounds(_ => throw new InvalidOperationException("the bounds were cached"));

        Assert.AreEqual(expected, first);
        Assert.AreEqual(expected, second);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void BoundsSlot_ConcurrentReadersSeeTheSameValue()
    {
        for (int round = 0; round < 50; round++)
        {
            Path path = ThreeSubpaths();
            var expected = new RectangleF(round, -round, 10f + round, 20f);
            var results = new RectangleF[8];
            using var start = new Barrier(results.Length);

            // Threads of their own: Parallel.For waits for the pool of a busy process to give it a thread for each reader.
            Thread[] readers = [.. Enumerable.Range(0, results.Length).Select(i => new Thread(() =>
            {
                start.SignalAndWait();
                results[i] = path.GetOrComputeBounds(_ => expected);
            }))];
            Array.ForEach(readers, static reader => reader.Start());
            Array.ForEach(readers, static reader => reader.Join());

            foreach (RectangleF result in results)
            {
                Assert.AreEqual(expected, result);
            }
        }
    }

    [TestMethod]
    public void EightThreads_ReadTheSamePath_SeeIdenticalContent()
    {
        Path path = ThreeSubpaths();
        string expected = path.ToString();
        int hash = path.GetHashCode();
        string[] results = new string[8];

        Parallel.For(0, results.Length, i =>
        {
            string last = string.Empty;
            for (int repeat = 0; repeat < 100; repeat++)
            {
                last = $"{path} {path.GetHashCode()} {path.SubpathCount}";
            }

            results[i] = last;
        });

        foreach (string result in results)
        {
            Assert.AreEqual($"{expected} {hash} 3", result);
        }
    }

    private static int CountSubpathVerbs(Path path)
    {
        int sum = 0;
        foreach (Subpath subpath in path.EnumerateSubpaths())
        {
            sum += subpath.Verbs.Length;
        }

        return sum;
    }
}
