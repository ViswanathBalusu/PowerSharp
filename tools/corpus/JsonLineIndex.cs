using System.Globalization;
using System.Text.Json;

namespace PowerSharp.CorpusTool;

/// <summary>
/// Maps JSON pointers of a document to the line on which the value starts, because <see cref="JsonDocument"/>
/// does not keep positions. Findings of the corpus tool are reported as <c>file(line)</c>.
/// </summary>
internal sealed class JsonLineIndex
{
    private readonly Dictionary<string, int> _lines;

    private JsonLineIndex(Dictionary<string, int> lines)
    {
        _lines = lines;
    }

    /// <summary>Escapes a property name or array index as one JSON pointer segment (RFC 6901).</summary>
    /// <param name="segment">The raw segment.</param>
    /// <returns>The escaped segment.</returns>
    public static string Escape(string segment)
    {
        return segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    /// <summary>Builds the index of a UTF-8 JSON document that is already known to be well-formed.</summary>
    /// <param name="utf8">The document bytes, without a byte order mark.</param>
    /// <returns>The index.</returns>
    public static JsonLineIndex Build(ReadOnlySpan<byte> utf8)
    {
        List<int> lineStarts = [0];
        for (int i = 0; i < utf8.Length; i++)
        {
            if (utf8[i] == (byte)'\n')
            {
                lineStarts.Add(i + 1);
            }
        }

        Dictionary<string, int> lines = new(StringComparer.Ordinal);
        Stack<Frame> stack = new();
        Utf8JsonReader reader = new(utf8);
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    stack.Peek().Property = reader.GetString() ?? string.Empty;
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    stack.Pop();
                    break;
                default:
                    string pointer = stack.Count == 0 ? string.Empty : stack.Peek().NextChildPointer();
                    int index = lineStarts.BinarySearch((int)reader.TokenStartIndex);
                    lines[pointer] = (index >= 0 ? index : ~index - 1) + 1;
                    if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                    {
                        stack.Push(new Frame(pointer, reader.TokenType == JsonTokenType.StartArray));
                    }

                    break;
            }
        }

        return new JsonLineIndex(lines);
    }

    /// <summary>Returns the line of a pointer, or of its nearest ancestor when the pointer names a missing value.</summary>
    /// <param name="pointer">A JSON pointer; the empty string is the document root.</param>
    /// <returns>The 1-based line; 1 when nothing matches.</returns>
    public int LineOf(string pointer)
    {
        string current = pointer;
        while (true)
        {
            if (_lines.TryGetValue(current, out int line))
            {
                return line;
            }

            int slash = current.LastIndexOf('/');
            if (slash < 0)
            {
                return 1;
            }

            current = current[..slash];
        }
    }

    private sealed class Frame(string pointer, bool isArray)
    {
        private int _nextIndex;

        public string? Property { get; set; }

        public string NextChildPointer()
        {
            string segment = isArray ? (_nextIndex++).ToString(CultureInfo.InvariantCulture) : Escape(Property ?? string.Empty);
            return pointer + "/" + segment;
        }
    }
}
