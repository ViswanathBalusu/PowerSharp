// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace PowerSharp.Agents;

/// <summary>Computes the patch from one state to the next by the rule of spec 41 section 6.3. It works on the JSON, so that a patch is right for whatever is written.</summary>
internal static class StatePatchWriter
{
    // The lists that are compared item by item. A list elsewhere is a value like any other.
    private static readonly string[] s_lists = ["/slides", "/interactions", "/artifacts", "/lint/top", "/run/versions"];

    /// <summary>Compares two states.</summary>
    /// <param name="before">The JSON of the old state.</param>
    /// <param name="after">The JSON of the new state.</param>
    /// <returns>The patch, or <see langword="null"/> when it is larger than half of the new state, which is then sent instead.</returns>
    internal static StatePatch? Write(ReadOnlyMemory<byte> before, ReadOnlyMemory<byte> after)
    {
        using var old = JsonDocument.Parse(before);
        using var present = JsonDocument.Parse(after);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = AgentUiStateJson.Encoder }))
        {
            writer.WriteStartArray();
            WriteOperation(writer, "replace", "/seq", present.RootElement.GetProperty("seq"));
            CompareObjects(writer, string.Empty, old.RootElement, present.RootElement);
            writer.WriteEndArray();
        }

        return buffer.WrittenCount > after.Length / 2 ? null : new StatePatch(buffer.WrittenSpan.ToArray());
    }

    // Both objects have their members in the order of the schema, so walking through them side by side finds what appeared and what is gone in that order.
    private static void CompareObjects(Utf8JsonWriter writer, string path, JsonElement before, JsonElement after)
    {
        JsonProperty[] old = [.. before.EnumerateObject()];
        JsonProperty[] present = [.. after.EnumerateObject()];
        int i = 0;
        foreach (JsonProperty member in present)
        {
            string target = path + "/" + member.Name;
            if (!before.TryGetProperty(member.Name, out JsonElement known))
            {
                WriteOperation(writer, "add", target, member.Value);
                continue;
            }

            for (; old[i].Name != member.Name; i++)
            {
                WriteOperation(writer, "remove", path + "/" + old[i].Name, null);
            }

            i++;
            if (target != "/seq")
            {
                CompareValues(writer, target, known, member.Value);
            }
        }

        for (; i < old.Length; i++)
        {
            WriteOperation(writer, "remove", path + "/" + old[i].Name, null);
        }
    }

    private static void CompareValues(Utf8JsonWriter writer, string path, JsonElement before, JsonElement after)
    {
        if (AreEqual(before, after))
        {
            return;
        }

        if (before.ValueKind == JsonValueKind.Object && after.ValueKind == JsonValueKind.Object)
        {
            CompareObjects(writer, path, before, after);
        }
        else if (before.ValueKind != JsonValueKind.Array || after.ValueKind != JsonValueKind.Array || !s_lists.Contains(path) || !TryCompareLists(writer, path, before, after))
        {
            WriteOperation(writer, "replace", path, after);
        }
    }

    private static bool TryCompareLists(Utf8JsonWriter writer, string path, JsonElement before, JsonElement after)
    {
        JsonElement[] old = [.. before.EnumerateArray()];
        JsonElement[] present = [.. after.EnumerateArray()];
        if (old.Length == present.Length)
        {
            for (int i = 0; i < old.Length; i++)
            {
                if (!AreEqual(old[i], present[i]))
                {
                    WriteOperation(writer, "replace", path + "/" + i.ToString(CultureInfo.InvariantCulture), present[i]);
                }
            }

            return true;
        }

        if (old.Length > present.Length || old.Where((item, i) => !AreEqual(item, present[i])).Any())
        {
            return false;
        }

        foreach (JsonElement item in present.Skip(old.Length))
        {
            WriteOperation(writer, "add", path + "/-", item);
        }

        return true;
    }

    private static void WriteOperation(Utf8JsonWriter writer, string operation, string path, JsonElement? value)
    {
        writer.WriteStartObject();
        writer.WriteString("op"u8, operation);
        writer.WriteString("path"u8, path);
        if (value is { } element)
        {
            writer.WritePropertyName("value"u8);
            writer.WriteRawValue(JsonMarshal.GetRawUtf8Value(element), skipInputValidation: true);
        }

        writer.WriteEndObject();
    }

    // Both were written by the same writer, so equal values have equal bytes.
    private static bool AreEqual(JsonElement before, JsonElement after)
    {
        return JsonMarshal.GetRawUtf8Value(before).SequenceEqual(JsonMarshal.GetRawUtf8Value(after));
    }
}
