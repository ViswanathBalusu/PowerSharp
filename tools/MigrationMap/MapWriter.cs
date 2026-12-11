using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PowerSharp.MigrationMap;

/// <summary>Writes <c>api-map.json</c> deterministically (T37.05.03, FR-CMP-029).</summary>
internal static class MapWriter
{
    /// <summary>The <c>schemaVersion</c> value of the generated file.</summary>
    public const string SchemaVersion = "1.0";

    /// <summary>Gets the wire name of a status.</summary>
    /// <param name="status">The status.</param>
    /// <returns><c>mapped</c>, <c>partial</c>, <c>outOfScope</c> or <c>notApplicable</c>.</returns>
    public static string StatusName(MappingStatus status)
    {
        return status switch
        {
            MappingStatus.Mapped => "mapped",
            MappingStatus.Partial => "partial",
            MappingStatus.OutOfScope => "outOfScope",
            MappingStatus.NotApplicable => "notApplicable",
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };
    }

    /// <summary>Renders the map as JSON: 2-space indentation, LF line endings, a final newline, fixed property order.</summary>
    /// <param name="result">The joined map, already sorted by namespace and type.</param>
    /// <returns>The UTF-8 bytes of the document, without a byte order mark.</returns>
    public static byte[] Render(MapResult result)
    {
        using MemoryStream stream = new();
        JsonWriterOptions options = new()
        {
            Indented = true,
            IndentCharacter = ' ',
            IndentSize = 2,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        using (Utf8JsonWriter writer = new(stream, options))
        {
            writer.WriteStartObject();
            writer.WriteString("schemaVersion", SchemaVersion);
            writer.WriteString("notice", Notice.Text);
            writer.WriteStartArray("entries");
            foreach (MapEntry entry in result.Entries)
            {
                WriteEntry(writer, entry);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        stream.WriteByte((byte)'\n');
        return stream.ToArray();
    }

    /// <summary>Writes a generated file as UTF-8 without a byte order mark, creating its directory.</summary>
    /// <param name="path">Absolute path.</param>
    /// <param name="content">The bytes to write.</param>
    public static void WriteFile(string path, byte[] content)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(path, content);
    }

    /// <summary>Encodes text as UTF-8 without a byte order mark.</summary>
    /// <param name="text">The text, with LF line endings.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Utf8(string text)
    {
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);
    }

    private static void WriteEntry(Utf8JsonWriter writer, MapEntry entry)
    {
        writer.WriteStartObject();
        writer.WriteString("namespace", entry.Namespace);
        writer.WriteString("type", entry.Type);
        writer.WriteString("kind", "type");
        writer.WriteString("typeKind", entry.TypeKind);
        writer.WriteString("powerSharp", entry.PowerSharp);
        writer.WriteString("status", StatusName(entry.Status));
        writer.WriteStartArray("requirements");
        foreach (string id in entry.Requirements)
        {
            writer.WriteStringValue(id);
        }

        writer.WriteEndArray();
        writer.WriteString("chapter", entry.Chapter);
        writer.WriteString("priority", entry.Priority);
        writer.WriteString("notes", entry.Notes);
        writer.WriteBoolean("facade", entry.Facade);
        writer.WriteEndObject();
    }
}
