using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.CorpusTool;

/// <summary>
/// Writes a manifest as the text the committed manifests have: two-space indentation, one property per line in an
/// entry, nested objects and short arrays on one line, longer arrays one item per line, LF line ends, a final newline.
/// The same tree always gives the same bytes, so a command changes only the lines it means to change.
/// </summary>
internal static class ManifestWriter
{
    private const int InlineLimit = 100;

    /// <summary>Serializes a manifest.</summary>
    /// <param name="root">The manifest document.</param>
    /// <returns>The UTF-8 bytes without a byte order mark.</returns>
    public static byte[] Write(JsonObject root)
    {
        StringBuilder text = new();
        text.Append("{\n");
        int index = 0;
        foreach (KeyValuePair<string, JsonNode?> property in root)
        {
            text.Append("  ").Append(Quote(property.Key)).Append(": ");
            if (property.Key == "entries" && property.Value is JsonArray entries)
            {
                WriteEntries(text, entries);
            }
            else
            {
                WriteInline(text, property.Value);
            }

            text.Append(++index < root.Count ? ",\n" : "\n");
        }

        text.Append("}\n");
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text.ToString());
    }

    private static void WriteEntries(StringBuilder text, JsonArray entries)
    {
        if (entries.Count == 0)
        {
            text.Append("[]");
            return;
        }

        text.Append("[\n");
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] is JsonObject entry)
            {
                WriteEntry(text, entry);
            }
            else
            {
                text.Append("    ");
                WriteInline(text, entries[i]);
            }

            text.Append(i + 1 < entries.Count ? ",\n" : "\n");
        }

        text.Append("  ]");
    }

    private static void WriteEntry(StringBuilder text, JsonObject entry)
    {
        if (entry.Count == 0)
        {
            text.Append("    {}");
            return;
        }

        text.Append("    {\n");
        int index = 0;
        foreach (KeyValuePair<string, JsonNode?> property in entry)
        {
            string key = Quote(property.Key);
            text.Append("      ").Append(key).Append(": ");
            if (property.Value is JsonArray array && array.Count > 0 && !FitsInline(array, 6 + key.Length + 2))
            {
                text.Append("[\n");
                for (int i = 0; i < array.Count; i++)
                {
                    text.Append("        ");
                    WriteInline(text, array[i]);
                    text.Append(i + 1 < array.Count ? ",\n" : "\n");
                }

                text.Append("      ]");
            }
            else
            {
                WriteInline(text, property.Value);
            }

            text.Append(++index < entry.Count ? ",\n" : "\n");
        }

        text.Append("    }");
    }

    private static bool FitsInline(JsonArray array, int prefixLength)
    {
        StringBuilder probe = new();
        WriteInline(probe, array);
        return prefixLength + probe.Length <= InlineLimit;
    }

    private static void WriteInline(StringBuilder text, JsonNode? node)
    {
        switch (node)
        {
            case null:
                text.Append("null");
                break;
            case JsonObject obj:
                if (obj.Count == 0)
                {
                    text.Append("{}");
                    break;
                }

                text.Append("{ ");
                bool firstProperty = true;
                foreach (KeyValuePair<string, JsonNode?> property in obj)
                {
                    if (!firstProperty)
                    {
                        text.Append(", ");
                    }

                    firstProperty = false;
                    text.Append(Quote(property.Key)).Append(": ");
                    WriteInline(text, property.Value);
                }

                text.Append(" }");
                break;
            case JsonArray array:
                text.Append('[');
                for (int i = 0; i < array.Count; i++)
                {
                    if (i > 0)
                    {
                        text.Append(", ");
                    }

                    WriteInline(text, array[i]);
                }

                text.Append(']');
                break;
            case JsonValue value:
                text.Append(value.GetValueKind() == JsonValueKind.String ? Quote(value.GetValue<string>()) : value.ToJsonString());
                break;
            default:
                throw new InvalidOperationException("Unsupported JSON node.");
        }
    }

    private static string Quote(string value)
    {
        return "\"" + JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\"";
    }
}
