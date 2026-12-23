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
    [DoNotParallelize] // Its threads must get processors: with the other tests of the assembly they wait longer for one than the limit allows.
    public void BoundsSlot_ConcurrentReadersSeeTheSameValue()
    {
        const int Rounds = 50;
        const int Readers = 8;
        Path[] paths = [.. Enumerable.Range(0, Rounds).Select(static _ => ThreeSubpaths())];
        var results = new RectangleF[Rounds, Readers];
        using var start = new Barrier(Readers);

        // Threads of their own: Parallel.For waits for the pool of a busy process to give it a thread for each reader. The same threads read every
        // path, because a new thread per reader and round takes most of the time limit on a busy computer.
        Thread[] readers = [.. Enumerable.Range(0, Readers).Select(i => new Thread(() =>
        {
            for (int round = 0; round < Rounds; round++)
            {
                var expected = new RectangleF(round, -round, 10f + round, 20f);
                start.SignalAndWait();
                results[round, i] = paths[round].GetOrComputeBounds(_ => expected);
            }
        }))];
        Array.ForEach(readers, static reader => reader.Start());
        Array.ForEach(readers, static reader => reader.Join());

        for (int round = 0; round < Rounds; round++)
        {
            for (int i = 0; i < Readers; i++)
            {
                Assert.AreEqual(new RectangleF(round, -round, 10f + round, 20f), results[round, i]);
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
