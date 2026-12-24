// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary>A list of a result that can lose its last items, by the names of the members that lead to it.</summary>
/// <param name="Path">The member names; a number is an index of an array.</param>
/// <param name="RefsOf">Gives the refs that an item stands for.</param>
internal sealed record TrimmableList(string[] Path, Func<JsonNode, IEnumerable<string>> RefsOf)
{
    /// <summary>A list whose items have one ref each.</summary>
    internal static TrimmableList Of(string path, string refMember)
    {
        return new TrimmableList(path.Split('.'), item => item is JsonObject members && members[refMember] is JsonValue value ? [value.GetValue<string>()] : []);
    }

    /// <summary>A list whose items have a list of refs each.</summary>
    internal static TrimmableList OfMany(string path, string refsMember)
    {
        return new TrimmableList(path.Split('.'), item => ((item as JsonObject)?[refsMember] as JsonArray)?.Select(static reference => reference!.GetValue<string>()) ?? []);
    }

    /// <summary>A list whose items have no refs.</summary>
    internal static TrimmableList Plain(string path)
    {
        return new TrimmableList(path.Split('.'), static _ => []);
    }

    /// <summary>The operations of an apply result, which list what they touched.</summary>
    internal static TrimmableList Operations { get; } = new(["operations"], RefsOfOperation);

    internal JsonArray? Find(JsonObject root)
    {
        JsonNode? node = root;
        foreach (string name in Path)
        {
            node = node is JsonArray array ? array.ElementAtOrDefault(int.Parse(name, CultureInfo.InvariantCulture)) : (node as JsonObject)?[name];
        }

        return node as JsonArray;
    }

    private static IEnumerable<string> RefsOfOperation(JsonNode item)
    {
        foreach (string name in (string[])["created", "changed", "deleted"])
        {
            foreach (JsonNode? reference in item[name] as JsonArray ?? [])
            {
                yield return reference!.GetValue<string>();
            }
        }
    }
}

/// <summary>
/// Keeps results within a number of estimated tokens (FR-AIS-102) by the rules of spec 38 section 5.3: whole items go, from the end of a list, never a
/// part of one; what is left says <c>truncated</c>, and <c>omitted</c> counts what went and names the first refs of it.
/// </summary>
internal sealed class ResultBudget(int maxTokens, ITokenEstimator estimator)
{
    // At most this many refs are named, and they may take an eighth of the budget.
    private const int MaxRefs = 100;
    private const int RefShare = 8;

    internal int MaxTokens => maxTokens;

    /// <summary>Gets the tokens that are set aside for <c>omitted</c>.</summary>
    internal int Reserve => maxTokens / RefShare;

    internal bool Fits(string json)
    {
        return estimator.Count(json) <= maxTokens;
    }

    /// <summary>Shortens a result until it fits. The lists give way in the order in which they are named.</summary>
    /// <exception cref="ToolFailureException">The result does not fit even without the items of the lists.</exception>
    internal string Fit(string json, params ReadOnlySpan<TrimmableList> lists)
    {
        if (Fits(json))
        {
            return json;
        }

        JsonObject root = ToolJson.Read(json);
        int target = maxTokens - Reserve;
        int total = estimator.Count(json);
        int count = 0;
        var refs = new List<string>();
        foreach (TrimmableList list in lists)
        {
            if (total <= target || list.Find(root) is not { } items)
            {
                continue;
            }

            // The items are estimated one by one from the end, which is exact enough to stop near the target; the loop below settles the rest.
            var removed = new List<string>();
            while (items.Count > 0 && total > target)
            {
                JsonNode? item = items[^1];
                total -= item is null ? 1 : estimator.Count(ToolJson.Write(item)) + 1;
                RemoveLast(items, list, removed);
                count++;
            }

            while (items.Count > 0 && total <= target && estimator.Count(ToolJson.Write(root)) > target)
            {
                RemoveLast(items, list, removed);
                count++;
            }

            if (items.Count == 0)
            {
                total = estimator.Count(ToolJson.Write(root));
            }

            removed.Reverse();
            refs.AddRange(removed);
        }

        AddOmitted(root, count, refs);
        string result = ToolJson.Write(root);
        if (!Fits(result))
        {
            string limit = MessageText.Invariant(maxTokens);
            throw new ToolFailureException(ToolError.Of(ToolError.LimitExceeded, "The result does not fit into " + limit + " tokens.") with
            {
                Expected = ["MaxResultTokens = " + limit],
                Hint = "Ask for less: a smaller scope, a lower detail level or fewer results.",
            });
        }

        return result;
    }

    /// <summary>Marks a result as cut and names what is missing.</summary>
    internal void AddOmitted(JsonObject root, int count, IEnumerable<string> refs)
    {
        root["truncated"] = true;
        if (count == 0)
        {
            return;
        }

        var omitted = new JsonObject { ["count"] = count };
        var named = new JsonArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // What the names around the refs take.
        int left = Reserve - 24;
        foreach (string item in refs)
        {
            if (!seen.Add(item))
            {
                continue;
            }

            left -= estimator.Count("\"" + item + "\",");
            if (left < 0 || named.Count == MaxRefs)
            {
                break;
            }

            named.Add((JsonNode)item);
        }

        if (named.Count > 0)
        {
            omitted["refs"] = named;
        }

        root["omitted"] = omitted;
    }

    private static void RemoveLast(JsonArray items, TrimmableList list, List<string> removed)
    {
        if (items[^1] is { } item)
        {
            int start = removed.Count;
            removed.AddRange(list.RefsOf(item));
            removed.Reverse(start, removed.Count - start);
        }

        items.RemoveAt(items.Count - 1);
    }
}
