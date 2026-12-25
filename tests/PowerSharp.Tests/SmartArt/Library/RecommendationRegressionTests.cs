// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>
/// The best three layouts of node trees of all shapes (T18.31.03). The expected values were computed from the formula of spec 18 section 6.13 and the identity
/// table by a script of its own, not by the recommender.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-260")]
public sealed class RecommendationRegressionTests
{
    [TestMethod]
    public void EveryTree_GetsItsBestThreeLayouts()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("tests/PowerSharp.Tests/SmartArt/Library/RecommendationFixtures.json")));
        JsonElement[] cases = [.. document.RootElement.EnumerateArray()];
        Assert.IsGreaterThanOrEqualTo(40, cases.Length);
        var wrong = new List<string>();
        foreach (JsonElement tree in cases)
        {
            int[] levels = [.. tree.GetProperty("levels").EnumerateArray().Select(static level => level.GetInt32())];
            int[] assistants = [.. tree.GetProperty("assistants").EnumerateArray().Select(static index => index.GetInt32())];
            var options = new LayoutRecommendationOptions(
                tree.GetProperty("category").GetString() is { } category ? Enum.Parse<SmartArtCategory>(category, ignoreCase: true) : null);
            int next = 0;
            IReadOnlyList<SmartArtNodeSpec> nodes = Nodes(levels, assistants, new string('x', tree.GetProperty("textLength").GetInt32()), ref next, 1);

            LayoutRecommender.Features features = LayoutRecommender.FeaturesOf(nodes) with { HasPictures = tree.GetProperty("pictures").GetBoolean() };
            IReadOnlyList<LayoutRecommendation> found = LayoutRecommender.Recommend(SmartArtLibrary.BuiltIn, features, options);

            string expected = string.Join(", ", tree.GetProperty("expected").EnumerateArray().Select(static entry => entry.GetProperty("layout").GetString() + " " + entry.GetProperty("score").GetDouble()));
            string actual = string.Join(", ", found.Select(static entry => entry.Layout + " " + entry.Score));
            if (expected != actual)
            {
                wrong.Add(tree.GetProperty("name").GetString() + ": expected " + expected + "; got " + actual);
            }
        }

        Assert.IsEmpty(wrong, string.Join(Environment.NewLine, wrong));
    }

    private static List<SmartArtNodeSpec> Nodes(int[] levels, int[] assistants, string text, ref int next, int level)
    {
        var nodes = new List<SmartArtNodeSpec>();
        while (next < levels.Length && levels[next] == level)
        {
            bool isAssistant = assistants.Contains(next);
            next++;
            nodes.Add(new SmartArtNodeSpec(text, Nodes(levels, assistants, text, ref next, level + 1), isAssistant));
        }

        return nodes;
    }
}
