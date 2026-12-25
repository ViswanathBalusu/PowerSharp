// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>The scores and exclusions of the layout recommendation (T18.31.02, spec 18 section 6.13).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-260")]
[Requirement("FR-SMA-261")]
public sealed class LayoutRecommenderTests
{
    [TestMethod]
    public void Capacity_LosesPointsForEachNodeAboveTheRecommendation()
    {
        // Basic Process recommends 8: with 12 nodes capacity is 1 - 4/8, so 25 of the 50 points; texts and structure are full.
        LayoutRecommendation process = One(Flat(12, 1), SmartArtCategory.Process, static found => found.Layout == SmartArtLayout.BasicProcess);

        Assert.AreEqual(75, process.Score);
        Assert.AreEqual("12 top-level nodes exceed the recommended 8", process.Reasons[0]);
        Assert.AreEqual("made for a flat tree; tree depth is 1", process.Reasons[2]);
    }

    [TestMethod]
    public void TextAndStructure_AreScored()
    {
        SmartArtLayoutInfo info = SmartArtLibrary.BuiltIn.Layouts.Single(static entry => entry.Layout == SmartArtLayout.BasicProcess);
        int capacity = LayoutTraits.Of(info).TextCapacity!.Value;
        int longest = capacity * 2;

        // Half the capacity of the text gives 15 of 30 points, a supported class 10 of 20.
        LayoutRecommendation found = One([new SmartArtNodeSpec(new string('x', longest), [new("y")])], SmartArtCategory.Process, static entry => entry.Layout == SmartArtLayout.BasicProcess);

        Assert.AreEqual(75, found.Score);
        Assert.AreEqual("the longest text of " + longest + " characters exceeds the capacity of " + capacity, found.Reasons[1]);
        Assert.AreEqual("also takes a two-level tree; tree depth is 2", found.Reasons[2]);
    }

    [TestMethod]
    public void Assistants_LeaveOnlyTheLayoutsWithAPlaceForThem()
    {
        IReadOnlyList<LayoutRecommendation> found = SmartArtLibrary.BuiltIn.RecommendLayouts(
            [new("Boss", [new("Aide", IsAssistant: true), new("Staff")])], new LayoutRecommendationOptions(MaxResults: 10, AllowHiddenNodes: true));

        Assert.AreSequenceEqual([SmartArtLayout.OrganizationChart], found.Select(static entry => entry.Layout).ToArray());
    }

    [TestMethod]
    public void WhenNoLayoutQualifies_ThoseThatHideTheFewestAreReturned()
    {
        // No available layout of lists has a place for assistants.
        IReadOnlyList<LayoutRecommendation> found = SmartArtLibrary.BuiltIn.RecommendLayouts(
            [new("A", [new("B", IsAssistant: true)])], new LayoutRecommendationOptions(SmartArtCategory.List, MaxResults: 10));

        Assert.HasCount(2, found);
        Assert.IsTrue(found.All(static entry => entry.Reasons.Contains("has no place for assistants")));
    }

    [TestMethod]
    public void EqualScores_AreOrderedByPriorityThenName()
    {
        IReadOnlyList<LayoutRecommendation> found = SmartArtLibrary.BuiltIn.RecommendLayouts(Flat(3, 1), new LayoutRecommendationOptions(MaxResults: 10));

        (double Score, string Priority, string Name)[] order = [.. found.Select(static entry =>
            (entry.Score, SmartArtLibrary.BuiltIn.Layouts.Single(info => info.Layout == entry.Layout).Priority, entry.Layout.ToString()))];
        Assert.AreSequenceEqual(order.OrderByDescending(static row => row.Score).ThenBy(static row => row.Priority, StringComparer.Ordinal).ThenBy(static row => row.Name, StringComparer.Ordinal).ToArray(), order);
        Assert.IsGreaterThan(1, order.Count(row => row.Score == order[0].Score));
        Assert.HasCount(3, SmartArtLibrary.BuiltIn.RecommendLayouts(Flat(3, 1)));
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SmartArtLibrary.BuiltIn.RecommendLayouts(Flat(1, 1), new LayoutRecommendationOptions(MaxResults: 0)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => SmartArtLibrary.BuiltIn.RecommendLayouts([null!]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => SmartArtLibrary.BuiltIn.RecommendLayouts(Flat(100_000, 1)));
    }

    private static SmartArtNodeSpec[] Flat(int count, int length)
    {
        return [.. Enumerable.Range(0, count).Select(_ => new SmartArtNodeSpec(new string('x', length)))];
    }

    private static LayoutRecommendation One(IReadOnlyList<SmartArtNodeSpec> nodes, SmartArtCategory category, Func<LayoutRecommendation, bool> which)
    {
        return SmartArtLibrary.BuiltIn.RecommendLayouts(nodes, new LayoutRecommendationOptions(category, MaxResults: 10)).Single(which);
    }
}
