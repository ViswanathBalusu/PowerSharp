// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Numerics;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Geometry;

/// <summary>The pooled points of T17.29.01.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-CHR-010")]
public sealed class PointBufferTests
{
    [TestMethod]
    public void Points_AreCopied_BeforeTheArrayGoesBack()
    {
        ImmutableArray<int> first = Collect(1, 5);
        ImmutableArray<int> second = Collect(100, 5);

        Assert.IsTrue(first.AsSpan().SequenceEqual([1, 2, 3, 4, 5]));
        Assert.IsTrue(second.AsSpan().SequenceEqual([100, 101, 102, 103, 104]));
        Assert.IsTrue(Collect(0, 0).IsEmpty);
    }

    [TestMethod]
    public void MorePointsThanPlaces_AreRefused()
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(static () =>
        {
            using var buffer = new PointBuffer<int>(1);
            buffer.Add(1);
            buffer.Add(2);
        });
    }

    // Only the array of the result: 16 bytes for each point, and not the arrays that a growing list leaves behind.
    [TestMethod]
    public void OnlyTheResult_IsAllocated()
    {
        // The first use of a size fills the pool.
        _ = Allocate(20_000) + Allocate(1000);
        long few = Allocate(1000);
        long many = Allocate(20_000);

        Assert.IsLessThan(200, Math.Abs(many - few - (19_000 * 16)));
    }

    private static long Allocate(int points)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        using var buffer = new PointBuffer<Vector4>(points);
        for (int i = 0; i < points; i++)
        {
            buffer.Add(new Vector4(i));
        }

        Assert.HasCount(points, buffer.ToImmutable());
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static ImmutableArray<int> Collect(int start, int count)
    {
        using var buffer = new PointBuffer<int>(count);
        for (int i = 0; i < count; i++)
        {
            buffer.Add(start + i);
        }

        return buffer.ToImmutable();
    }
}
