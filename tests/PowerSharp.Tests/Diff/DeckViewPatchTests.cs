// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Diffing;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Diff;

/// <summary>Tests of the JSON Patch of a deck diff (T40.02.02, FR-ENH-004): applied to the view before, it gives the view after.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-004")]
public sealed class DeckViewPatchTests
{
    private static readonly DescribeOptions s_full = new(DetailLevel.Full, IncludeHidden: true);

    public static IEnumerable<string> Names => DiffFixtureBuilder.All.Select(static fixture => fixture.Name);

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void ThePatch_TurnsTheViewBeforeIntoTheViewAfter(string name)
    {
        (Presentation before, Presentation after) = DiffFixtureBuilder.All.Single(fixture => fixture.Name == name).Build();
        using (before)
        using (after)
        {
            DeckView was = before.Describe(s_full);
            DeckView now = after.Describe(s_full);

            string patch = Presentation.Diff(before, after).ToJsonPatch(was, now);

            JsonNode result = Apply(JsonNode.Parse(was.ToJson())!, JsonNode.Parse(patch)!.AsArray());
            Assert.IsTrue(JsonNode.DeepEquals(JsonNode.Parse(now.ToJson()), result), patch);
        }
    }

    [TestMethod]
    public void AMovedSlide_IsOneMove()
    {
        (Presentation before, Presentation after) = DiffFixtureBuilder.All.Single(static fixture => fixture.Name == "slide-moved").Build();
        using (before)
        using (after)
        {
            JsonArray patch = JsonNode.Parse(Presentation.Diff(before, after).ToJsonPatch(before.Describe(s_full), after.Describe(s_full)))!.AsArray();

            JsonNode move = Assert.ContainsSingle(patch.Where(static operation => (string?)operation!["op"] == "move"))!;
            Assert.EndsWith("/slides/0", (string)move["from"]!);
            Assert.EndsWith("/slides/2", (string)move["path"]!);
        }
    }

    [TestMethod]
    public void AViewWithLessDetail_IsRefused()
    {
        using Presentation deck = DiffFixtureBuilder.BaseDeck();
        DeckView full = deck.Describe(s_full);
        DeckView content = deck.Describe(new DescribeOptions(DetailLevel.Content));

        Assert.AreEqual("[]", DeckDiff.Empty.ToJsonPatch(full, full));
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = DeckDiff.Empty.ToJsonPatch(content, full));
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = DeckDiff.Empty.ToJsonPatch(full, content));
    }

    // RFC 6902 section 4, without "copy" and "test", which the writer does not use.
    private static JsonNode Apply(JsonNode document, JsonArray patch)
    {
        foreach (JsonNode? operation in patch)
        {
            string path = (string)operation!["path"]!;
            switch ((string)operation["op"]!)
            {
                case "add":
                    document = Add(document, path, operation["value"]?.DeepClone());
                    break;
                case "remove":
                    _ = Remove(document, path);
                    break;
                case "replace" when path.Length == 0:
                    document = operation["value"]!.DeepClone();
                    break;
                case "replace":
                    (JsonNode parent, string key) = Find(document, path);
                    if (parent is JsonArray list)
                    {
                        list[int.Parse(key, CultureInfo.InvariantCulture)] = operation["value"]?.DeepClone();
                    }
                    else
                    {
                        Assert.IsTrue(parent.AsObject().ContainsKey(key), path);
                        parent[key] = operation["value"]?.DeepClone();
                    }

                    break;
                case "move":
                    document = Add(document, path, Remove(document, (string)operation["from"]!));
                    break;
                default:
                    Assert.Fail("An unknown operation: " + operation.ToJsonString());
                    break;
            }
        }

        return document;
    }

    private static JsonNode Add(JsonNode document, string path, JsonNode? value)
    {
        (JsonNode parent, string key) = Find(document, path);
        if (parent is JsonArray list)
        {
            list.Insert(int.Parse(key, CultureInfo.InvariantCulture), value);
        }
        else
        {
            parent[key] = value;
        }

        return document;
    }

    private static JsonNode? Remove(JsonNode document, string path)
    {
        (JsonNode parent, string key) = Find(document, path);
        JsonNode? value;
        if (parent is JsonArray list)
        {
            int index = int.Parse(key, CultureInfo.InvariantCulture);
            value = list[index];
            list.RemoveAt(index);
        }
        else
        {
            value = parent[key];
            Assert.IsTrue(parent.AsObject().Remove(key), path);
        }

        return value;
    }

    private static (JsonNode Parent, string Key) Find(JsonNode document, string path)
    {
        string[] steps = [.. path.Split('/').Skip(1).Select(static step => step.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal))];
        JsonNode node = document;
        foreach (string step in steps[..^1])
        {
            node = (node is JsonArray list ? list[int.Parse(step, CultureInfo.InvariantCulture)] : node[step])!;
        }

        return (node, steps[^1]);
    }
}
