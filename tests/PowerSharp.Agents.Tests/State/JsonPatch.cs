// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.Agents.Tests.State;

/// <summary>
/// Applies a JSON Patch as RFC 6902 describes it, written from the RFC and without the code of the host (TR-AGT-008). It fails where the RFC says that a patch fails. The tests of
/// the adapters compile this file too; each project says itself how the result is written.
/// </summary>
internal static partial class JsonPatch
{
    private static readonly JsonSerializerOptions s_options = new() { Encoder = Encoder };

    internal static byte[] Apply(ReadOnlyMemory<byte> document, ReadOnlyMemory<byte> patch)
    {
        JsonNode root = JsonNode.Parse(document.Span)!;
        foreach (JsonNode? operation in JsonNode.Parse(patch.Span)!.AsArray())
        {
            JsonObject members = operation!.AsObject();
            string path = members["path"]!.GetValue<string>();
            string kind = members["op"]!.GetValue<string>();
            string[] tokens = [.. path.Split('/').Skip(1).Select(token => token.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal))];
            Assert.IsTrue(path.StartsWith('/') && tokens.Length > 0, "The host never replaces the whole document: " + path);
            JsonNode parent = root;
            foreach (string token in tokens[..^1])
            {
                parent = (parent is JsonArray list ? list[Index(token, list.Count - 1)] : parent.AsObject()[token]) ?? throw new AssertFailedException("Nothing at " + path);
            }

            Apply(parent, tokens[^1], kind, members, path);
        }

        return Encoding.UTF8.GetBytes(root.ToJsonString(s_options));
    }

    private static void Apply(JsonNode parent, string token, string kind, JsonObject members, string path)
    {
        if (kind != "remove")
        {
            Assert.IsTrue(members.ContainsKey("value"), "An operation without a value: " + path);
        }

        JsonNode? value = members["value"]?.DeepClone();
        if (parent is JsonArray list)
        {
            switch (kind)
            {
                case "add":
                    list.Insert(token == "-" ? list.Count : Index(token, list.Count), value);
                    break;
                case "replace":
                    list[Index(token, list.Count - 1)] = value;
                    break;
                case "remove":
                    list.RemoveAt(Index(token, list.Count - 1));
                    break;
                default:
                    Assert.Fail("Unknown operation " + kind);
                    break;
            }

            return;
        }

        JsonObject target = parent.AsObject();
        Assert.IsTrue(kind == "add" || target.ContainsKey(token), "Nothing at " + path);
        switch (kind)
        {
            case "add":
            case "replace":
                target[token] = value;
                break;
            case "remove":
                _ = target.Remove(token);
                break;
            default:
                Assert.Fail("Unknown operation " + kind);
                break;
        }
    }

    private static int Index(string token, int last)
    {
        int index = int.Parse(token, NumberStyles.None, CultureInfo.InvariantCulture);
        Assert.IsTrue(index <= last && token == index.ToString(CultureInfo.InvariantCulture), "No item " + token);
        return index;
    }
}
