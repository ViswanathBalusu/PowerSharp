// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Diffing;

/// <summary>
/// Writes the JSON Patch (RFC 6902) between two <c>Full</c> views (spec 40 FR-ENH-004, T40.02.02), with JSON Pointers (RFC 6901) into the document as it is when the
/// operation is applied.
/// </summary>
/// <remarks>
/// In a list whose items all have a <c>ref</c>, items are paired by it, or by the pairs of the diff when an element has another ref in each deck; the patch removes, moves and
/// adds items and then changes the paired ones. The items of any other list are paired from both ends. The document is walked once; a list of <i>n</i> items takes at most
/// O(<i>n</i>²) steps when all of it moves.
/// </remarks>
internal sealed class DeckViewPatch
{
    // Views nest as deep as the groups of a deck.
    private static readonly JsonDocumentOptions s_options = new() { MaxDepth = 512 };

    private readonly Utf8JsonWriter _json;
    private readonly Dictionary<string, string> _afterOfBefore;

    private DeckViewPatch(Utf8JsonWriter json, Dictionary<string, string> afterOfBefore)
    {
        _json = json;
        _afterOfBefore = afterOfBefore;
    }

    /// <summary>Creates the patch.</summary>
    internal static string Create(DeckDiff diff, DeckView before, DeckView after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (before.Detail != DetailLevel.Full)
        {
            throw new ArgumentException("The view must have the detail level Full.", nameof(before));
        }

        if (after.Detail != DetailLevel.Full)
        {
            throw new ArgumentException("The view must have the detail level Full.", nameof(after));
        }

        var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DiffSlide slide in diff.Slides)
        {
            Pair(slide.BeforeRef, slide.AfterRef);
        }

        foreach (DiffChange change in diff.Changes)
        {
            Pair(change.BeforeRef, change.AfterRef);
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            using var was = JsonDocument.Parse(before.ToJson(), s_options);
            using var now = JsonDocument.Parse(after.ToJson(), s_options);
            json.WriteStartArray();
            new DeckViewPatch(json, pairs).CompareValues(string.Empty, was.RootElement, now.RootElement);
            json.WriteEndArray();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);

        void Pair(ElementRef? from, ElementRef? to)
        {
            if (from is { Range: null } && to is { Range: null })
            {
                _ = pairs.TryAdd(from.ToString(), to.ToString());
            }
        }
    }

    private void CompareValues(string path, JsonElement before, JsonElement after)
    {
        if (before.ValueKind == JsonValueKind.Object && after.ValueKind == JsonValueKind.Object)
        {
            CompareObjects(path, before, after);
        }
        else if (before.ValueKind == JsonValueKind.Array && after.ValueKind == JsonValueKind.Array)
        {
            CompareArrays(path, before, after);
        }
        else if (!DiffJsonEquality.ValueEquals(before, after))
        {
            Write("replace", path, null, after);
        }
    }

    private void CompareObjects(string path, JsonElement before, JsonElement after)
    {
        foreach (JsonProperty member in before.EnumerateObject())
        {
            if (!after.TryGetProperty(member.Name, out _))
            {
                Write("remove", Child(path, member.Name), null, null);
            }
        }

        foreach (JsonProperty member in after.EnumerateObject())
        {
            string child = Child(path, member.Name);
            if (before.TryGetProperty(member.Name, out JsonElement was))
            {
                CompareValues(child, was, member.Value);
            }
            else
            {
                Write("add", child, null, member.Value);
            }
        }
    }

    private void CompareArrays(string path, JsonElement before, JsonElement after)
    {
        JsonElement[] was = [.. before.EnumerateArray()];
        JsonElement[] now = [.. after.EnumerateArray()];
        if (Keys(now) is { } keys && Keys(was) is { } old)
        {
            HashSet<string> wanted = keys.ToHashSet(StringComparer.Ordinal);
            for (int i = 0; i < old.Length; i++)
            {
                if (_afterOfBefore.TryGetValue(old[i], out string? other))
                {
                    old[i] = other;
                }
            }

            if (old.Distinct(StringComparer.Ordinal).Count() == old.Length)
            {
                CompareKeyed(path, was, old, now, keys, wanted);
                return;
            }
        }

        CompareUnkeyed(path, was, now);
    }

    private void CompareKeyed(string path, JsonElement[] was, string[] oldKeys, JsonElement[] now, string[] keys, HashSet<string> wanted)
    {
        var items = new List<(string Key, JsonElement Value)>(was.Length);
        for (int i = 0; i < was.Length; i++)
        {
            items.Add((oldKeys[i], was[i]));
        }

        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(items[i].Key))
            {
                Write("remove", Child(path, i), null, null);
                items.RemoveAt(i);
            }
        }

        // From here on "items" is the list as a reader of the patch has it.
        for (int j = 0; j < now.Length; j++)
        {
            int at = j < items.Count && string.Equals(items[j].Key, keys[j], StringComparison.Ordinal) ? j : items.FindIndex(j, item => string.Equals(item.Key, keys[j], StringComparison.Ordinal));
            if (at < 0)
            {
                Write("add", Child(path, j), null, now[j]);
                items.Insert(j, (keys[j], now[j]));
            }
            else if (at != j)
            {
                // One item that went back is one move, not a move of each item that it passed.
                int target = Array.IndexOf(keys, items[j].Key);
                if (at == j + 1 && target > j + 1)
                {
                    int to = Math.Min(target, items.Count - 1);
                    Write("move", Child(path, to), Child(path, j), null);
                    (string Key, JsonElement Value) item = items[j];
                    items.RemoveAt(j);
                    items.Insert(to, item);
                }
                else
                {
                    Write("move", Child(path, j), Child(path, at), null);
                    (string Key, JsonElement Value) item = items[at];
                    items.RemoveAt(at);
                    items.Insert(j, item);
                }
            }
        }

        for (int j = 0; j < now.Length; j++)
        {
            CompareValues(Child(path, j), items[j].Value, now[j]);
        }
    }

    private void CompareUnkeyed(string path, JsonElement[] was, JsonElement[] now)
    {
        int start = 0;
        while (start < was.Length && start < now.Length && DiffJsonEquality.ValueEquals(was[start], now[start]))
        {
            start++;
        }

        int endBefore = was.Length;
        int endAfter = now.Length;
        while (endBefore > start && endAfter > start && DiffJsonEquality.ValueEquals(was[endBefore - 1], now[endAfter - 1]))
        {
            endBefore--;
            endAfter--;
        }

        int common = Math.Min(endBefore, endAfter);
        for (int i = start; i < common; i++)
        {
            CompareValues(Child(path, i), was[i], now[i]);
        }

        for (int i = endBefore - 1; i >= common; i--)
        {
            Write("remove", Child(path, i), null, null);
        }

        for (int i = common; i < endAfter; i++)
        {
            Write("add", Child(path, i), null, now[i]);
        }
    }

    // The refs of the items, or null when an item has none or two have the same.
    private static string[]? Keys(JsonElement[] items)
    {
        string[] keys = new string[items.Length];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i].ValueKind != JsonValueKind.Object
                || !items[i].TryGetProperty("ref", out JsonElement reference)
                || reference.ValueKind != JsonValueKind.String
                || !seen.Add(keys[i] = reference.GetString()!))
            {
                return null;
            }
        }

        return keys;
    }

    private static string Child(string path, string name)
    {
        return path + "/" + name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    private static string Child(string path, int index)
    {
        return path + "/" + index.ToString(CultureInfo.InvariantCulture);
    }

    private void Write(string operation, string path, string? from, JsonElement? value)
    {
        _json.WriteStartObject();
        _json.WriteString("op", operation);
        if (from is not null)
        {
            _json.WriteString("from", from);
        }

        _json.WriteString("path", path);
        if (value is { } json)
        {
            _json.WritePropertyName("value");
            json.WriteTo(_json);
        }

        _json.WriteEndObject();
    }
}
