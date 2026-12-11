// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paints;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-031")]
[Requirement("FR-DLS-030")]
public sealed class GradientStopsTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);
    private static readonly float[] s_clampedOffsets = [0f, 0f, 0f, 1f, 1f];
    private static readonly float[] s_sortedOffsets = [0f, 0.2f, 0.2f, 0.5f, 0.5f];

    [TestMethod]
    public void Create_ClampsOffsetsToUnitInterval()
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(-0.5f, s_red),
            new GradientStop(0.25f, s_green),
            new GradientStop(7f, s_blue),
        ]);

        Assert.AreEqual(3, stops.Count);
        Assert.AreEqual(0f, stops[0].Offset);
        Assert.AreEqual(0.25f, stops[1].Offset);
        Assert.AreEqual(1f, stops[2].Offset);
        Assert.AreEqual(s_red, stops[0].Color);
        Assert.AreEqual(s_blue, stops[2].Color);
    }

    [TestMethod]
    public void Create_ClampsInfinitiesAndNegativeZero()
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(float.NegativeInfinity, s_red),
            new GradientStop(-0f, s_green),
            new GradientStop(float.PositiveInfinity, s_blue),
        ]);

        Assert.AreEqual(0f, stops[0].Offset);
        Assert.AreEqual(0, BitConverter.SingleToInt32Bits(stops[1].Offset), "-0 is stored as +0.");
        Assert.AreEqual(1f, stops[2].Offset);
    }

    [TestMethod]
    public void Create_OffsetsThatClampToTheSameValueKeepInputOrder()
    {
        // The clamp comes before the sort, so -1, 0 and -2 are three stops at offset 0 in the order given.
        var stops = GradientStops.Create(
        [
            new GradientStop(-1f, s_red),
            new GradientStop(0f, s_green),
            new GradientStop(-2f, s_blue),
            new GradientStop(5f, s_white),
            new GradientStop(1f, s_red),
        ]);

        CollectionAssert.AreEqual(new[] { s_red, s_green, s_blue, s_white, s_red }, stops.AsSpan().ToArray().Select(static s => s.Color).ToArray());
        CollectionAssert.AreEqual(s_clampedOffsets, stops.AsSpan().ToArray().Select(static s => s.Offset).ToArray());
    }

    [TestMethod]
    public void Create_SortsByOffsetAndKeepsInputOrderForEqualOffsets()
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0.5f, s_red),
            new GradientStop(0.2f, s_green),
            new GradientStop(0.5f, s_blue),
            new GradientStop(0.2f, s_white),
            new GradientStop(0f, s_blue),
        ]);

        CollectionAssert.AreEqual(s_sortedOffsets, stops.AsSpan().ToArray().Select(static s => s.Offset).ToArray());
        CollectionAssert.AreEqual(new[] { s_blue, s_green, s_white, s_red, s_blue }, stops.AsSpan().ToArray().Select(static s => s.Color).ToArray());
    }

    [TestMethod]
    public void Create_SortIsStableForManyStopsWithFewDistinctOffsets()
    {
        // 600 stops over five offsets in a fixed pseudo-random order; LINQ OrderBy is a documented stable sort.
        var input = new GradientStop[600];
        uint state = 12345u;
        for (int i = 0; i < input.Length; i++)
        {
            state = unchecked((state * 1664525u) + 1013904223u);
            float offset = (state >> 16) % 5 / 4f;
            input[i] = new GradientStop(offset, new ColorF(i / 600f, 0f, 0f, 1f));
        }

        GradientStop[] expected = input.OrderBy(static s => s.Offset).ToArray();

        var stops = GradientStops.Create(input);

        CollectionAssert.AreEqual(expected, stops.AsSpan().ToArray());
    }

    [TestMethod]
    public void Create_KeepsHardStopsInOrder()
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, s_red),
            new GradientStop(0.5f, s_red),
            new GradientStop(0.5f, s_blue),
            new GradientStop(1f, s_blue),
        ]);

        Assert.AreEqual(4, stops.Count);
        Assert.AreEqual(new GradientStop(0.5f, s_red), stops[1]);
        Assert.AreEqual(new GradientStop(0.5f, s_blue), stops[2]);
        Assert.IsFalse(stops.IsSolid);
    }

    [TestMethod]
    public void Create_SortedInputIsUnchanged()
    {
        GradientStop[] input = [new GradientStop(0f, s_red), new GradientStop(0.3f, s_green), new GradientStop(1f, s_blue)];

        var stops = GradientStops.Create(input);

        CollectionAssert.AreEqual(input, stops.AsSpan().ToArray());
    }

    [TestMethod]
    public void SingleStop_IsSolidAndItsOffsetIsClamped()
    {
        var stops = GradientStops.Create([new GradientStop(0.7f, s_green)]);
        var clamped = GradientStops.Create([new GradientStop(-3f, s_green)]);

        Assert.IsTrue(stops.IsSolid);
        Assert.AreEqual(1, stops.Count);
        Assert.AreEqual(s_green, stops[0].Color);
        Assert.AreEqual(0f, clamped[0].Offset);
    }

    [TestMethod]
    public void Solid_CreatesOneStopAtZero()
    {
        var stops = GradientStops.Solid(s_blue);

        Assert.IsTrue(stops.IsSolid);
        Assert.AreEqual(new GradientStop(0f, s_blue), stops[0]);
        Assert.AreEqual(stops, GradientStops.Create([new GradientStop(0f, s_blue)]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GradientStops.Solid(new ColorF(float.NaN, 0f, 0f, 1f)));
    }

    [TestMethod]
    public void TwoStops_AreNotSolid()
    {
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_red)]);

        Assert.IsFalse(stops.IsSolid);
    }

    [TestMethod]
    public void Create_Empty_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => GradientStops.Create(ReadOnlySpan<GradientStop>.Empty));
    }

    [TestMethod]
    public void Create_NanOffset_Throws()
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(float.NaN, s_blue)]));

        StringAssert.Contains(exception.Message, "stop 1");
    }

    [TestMethod]
    public void Create_NonFiniteColor_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GradientStops.Create([new GradientStop(0f, new ColorF(0f, float.NaN, 0f, 1f))]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GradientStops.Create([new GradientStop(0f, new ColorF(0f, 0f, 0f, float.PositiveInfinity))]));
    }

    [TestMethod]
    public void Create_CopiesTheInput()
    {
        GradientStop[] input = [new GradientStop(0f, s_red), new GradientStop(1f, s_blue)];
        var stops = GradientStops.Create(input);

        input[0] = new GradientStop(0f, s_green);

        Assert.AreEqual(s_red, stops[0].Color);
    }

    [TestMethod]
    public void Indexer_OutOfRange_Throws()
    {
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stops[-1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stops[2]);
    }

    [TestMethod]
    public void Equality_EquivalentStopListsAreEqualWithEqualHashCodes()
    {
        var sorted = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(0.5f, s_green), new GradientStop(1f, s_blue)]);
        var shuffled = GradientStops.Create([new GradientStop(1f, s_blue), new GradientStop(0f, s_red), new GradientStop(0.5f, s_green)]);
        var unclamped = GradientStops.Create([new GradientStop(-4f, s_red), new GradientStop(0.5f, s_green), new GradientStop(9f, s_blue)]);

        Assert.AreEqual(sorted, shuffled);
        Assert.AreEqual(sorted, unclamped);
        Assert.AreEqual(sorted.GetHashCode(), shuffled.GetHashCode());
        Assert.AreEqual(sorted.GetHashCode(), unclamped.GetHashCode());
        Assert.IsTrue(sorted.Equals((object)shuffled));
    }

    [TestMethod]
    public void Equality_DifferentStopsAreNotEqual()
    {
        var baseline = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);
        var otherColor = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_green)]);
        var otherOffset = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(0.9f, s_blue)]);
        var otherCount = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(0.5f, s_blue), new GradientStop(1f, s_blue)]);

        Assert.AreNotEqual(baseline, otherColor);
        Assert.AreNotEqual(baseline, otherOffset);
        Assert.AreNotEqual(baseline, otherCount);
        Assert.IsFalse(baseline.Equals((GradientStops?)null));
        Assert.IsFalse(baseline.Equals((object?)"stops"));
    }

    [TestMethod]
    public void Equality_HardStopOrderMatters()
    {
        var redThenBlue = GradientStops.Create([new GradientStop(0.5f, s_red), new GradientStop(0.5f, s_blue)]);
        var blueThenRed = GradientStops.Create([new GradientStop(0.5f, s_blue), new GradientStop(0.5f, s_red)]);

        Assert.AreNotEqual(redThenBlue, blueThenRed);
    }

    [TestMethod]
    public void ToString_UsesInvariantFormatting()
    {
        var stops = GradientStops.Create([new GradientStop(0.5f, new ColorF(0.25f, 0f, 1f, 1f)), new GradientStop(0f, s_red)]);

        Assert.AreEqual("[0: (1, 0, 0, 1), 0.5: (0.25, 0, 1, 1)]", stops.ToString());
    }

    [TestMethod]
    [Requirement("IR-DLS-001")]
    public void Types_AreImmutable()
    {
        ImmutabilityAssert.IsImmutable(typeof(GradientStops));
        ImmutabilityAssert.IsImmutable(typeof(GradientStop));
    }
}
