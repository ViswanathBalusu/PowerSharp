// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class CategoryAxisMapperTests
{
    [TestMethod]
    [DataRow(1, CrossBetween.Between, new[] { 60.0 }, new[] { 0.0, 120.0 })]
    [DataRow(1, CrossBetween.MidpointOfCategory, new[] { 60.0 }, new[] { 0.0, 120.0 })]
    [DataRow(2, CrossBetween.Between, new[] { 30.0, 90.0 }, new[] { 0.0, 60.0, 120.0 })]
    [DataRow(2, CrossBetween.MidpointOfCategory, new[] { 0.0, 120.0 }, new[] { 0.0, 120.0 })]
    public void Positions_and_ticks_follow_the_crossing_and_the_direction(int count, CrossBetween cross, double[] positions, double[] ticks)
    {
        CategoryAxisMapper forward = new(count, 120, cross, false);
        CategoryAxisMapper reversed = new(count, 120, cross, true);
        double[] forwardTicks = forward.TickPositions(1);
        double[] reversedTicks = reversed.TickPositions(1);
        for (int i = 0; i < count; i++)
        {
            Assert.AreEqual(positions[i], forward.PositionOf(i), 1e-9);
            Assert.AreEqual(120 - positions[i], reversed.PositionOf(i), 1e-9);
        }

        Assert.HasCount(ticks.Length, forwardTicks);
        for (int i = 0; i < ticks.Length; i++)
        {
            Assert.AreEqual(ticks[i], forwardTicks[i], 1e-9);
            Assert.AreEqual(120 - ticks[i], reversedTicks[i], 1e-9);
        }
    }

    [TestMethod]
    public void Twelve_categories_have_thirteen_boundaries_or_twelve_marks()
    {
        CategoryAxisMapper between = new(12, 120, CrossBetween.Between, false);
        CategoryAxisMapper on = new(12, 110, CrossBetween.MidpointOfCategory, true);
        Assert.AreEqual(5, between.PositionOf(0), 1e-9);
        Assert.AreEqual(115, between.PositionOf(11), 1e-9);
        Assert.HasCount(13, between.TickPositions(1));
        Assert.AreEqual(110, on.PositionOf(0), 1e-9);
        Assert.AreEqual(0, on.PositionOf(11), 1e-9);
        Assert.HasCount(12, on.TickPositions(1));
        Assert.AreEqual(10, on.SlotLength, 1e-9);
    }

    [TestMethod]
    public void Skipped_marks_count_from_the_first_category()
    {
        double[] ticks = new CategoryAxisMapper(12, 120, CrossBetween.Between, true).TickPositions(5);
        Assert.HasCount(3, ticks);
        Assert.AreEqual(120, ticks[0], 1e-9);
        Assert.AreEqual(70, ticks[1], 1e-9);
        Assert.AreEqual(20, ticks[2], 1e-9);
    }

    [TestMethod]
    public void No_categories_have_no_marks()
    {
        CategoryAxisMapper empty = new(0, 120, CrossBetween.Between, false);
        Assert.IsEmpty(empty.TickPositions(1));
        Assert.AreEqual(120, empty.SlotLength);
    }
}
