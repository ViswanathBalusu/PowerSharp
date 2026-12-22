// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Testing.Snapshots;

/// <summary>Writes JSON in the canonical form of RFC 8785 (JSON Canonicalization Scheme), for snapshots (FR-TST-301).</summary>
public static class JsonCanonicalizer
{
    private const int MaxDepth = 1000;

    /// <summary>Gives the canonical form of a JSON text: no white space, members sorted by their UTF-16 code units, strings and numbers as ECMAScript writes them.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The canonical form, without a final line end.</returns>
    /// <exception cref="JsonException">The text is not JSON, has two members of one name, a number outside the range of a double, or an unpaired surrogate.</exception>
    public static string Canonicalize(string json)
    {
        return Write(json, indent: false);
    }

    /// <summary>The canonical form with line ends and two spaces of indentation, so that a diff of two of them is readable. It is not RFC 8785.</summary>
    internal static string Indent(string json)
    {
        return Write(json, indent: true);
    }

    private static string Write(string json, bool indent)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxDepth });
        StringBuilder text = new(json.Length);
        WriteValue(text, document.RootElement, indent, 0);
        return text.ToString();
    }

    private static void WriteValue(StringBuilder text, JsonElement value, bool indent, int depth)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                List<(string Name, JsonElement Value)> members = [.. value.EnumerateObject().Select(static p => (Read(() => p.Name), p.Value))];
                members.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
                text.Append('{');
                for (int i = 0; i < members.Count; i++)
                {
                    if (i > 0)
                    {
                        if (string.Equals(members[i - 1].Name, members[i].Name, StringComparison.Ordinal))
                        {
                            throw new JsonException("An object has the member '" + members[i].Name + "' twice, which I-JSON (RFC 7493) does not allow.");
                        }

                        text.Append(',');
                    }

                    Break(text, indent, depth + 1);
                    WriteString(text, members[i].Name);
                    text.Append(indent ? ": " : ":");
                    WriteValue(text, members[i].Value, indent, depth + 1);
                }

                if (members.Count > 0)
                {
                    Break(text, indent, depth);
                }

                text.Append('}');
                break;

            case JsonValueKind.Array:
                text.Append('[');
                int count = 0;
                foreach (JsonElement item in value.EnumerateArray())
                {
                    if (count++ > 0)
                    {
                        text.Append(',');
                    }

                    Break(text, indent, depth + 1);
                    WriteValue(text, item, indent, depth + 1);
                }

                if (count > 0)
                {
                    Break(text, indent, depth);
                }

                text.Append(']');
                break;

            case JsonValueKind.String:
                WriteString(text, Read(() => value.GetString()!));
                break;

            case JsonValueKind.Number:
                WriteNumber(text, value.GetRawText());
                break;

            default:
                text.Append(value.GetRawText());
                break;
        }
    }

    // System.Text.Json reports an unpaired surrogate only when the string is read, and not as a JsonException.
    private static string Read(Func<string> read)
    {
        try
        {
            return read();
        }
        catch (InvalidOperationException ex)
        {
            throw new JsonException("A string has an unpaired surrogate.", ex);
        }
    }

    private static void Break(StringBuilder text, bool indent, int depth)
    {
        if (indent)
        {
            text.Append('\n').Append(' ', depth * 2);
        }
    }

    private static void WriteString(StringBuilder text, string value)
    {
        text.Append('"');
        foreach (char c in value)
        {
            _ = c switch
            {
                '"' => text.Append("\\\""),
                '\\' => text.Append("\\\\"),
                '\b' => text.Append("\\b"),
                '\t' => text.Append("\\t"),
                '\n' => text.Append("\\n"),
                '\f' => text.Append("\\f"),
                '\r' => text.Append("\\r"),
                < ' ' => text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)),
                _ => text.Append(c),
            };
        }

        text.Append('"');
    }

    // ECMAScript Number.prototype.toString (RFC 8785 section 3.2.2.3), from the shortest digits that give the double back.
    private static void WriteNumber(StringBuilder text, string raw)
    {
        double number = double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (!double.IsFinite(number))
        {
            throw new JsonException("The number " + raw + " is outside the range of a double.");
        }

        if (number == 0)
        {
            text.Append('0');
            return;
        }

        if (number < 0)
        {
            text.Append('-');
        }

        string shortest = Math.Abs(number).ToString("R", CultureInfo.InvariantCulture);
        int e = shortest.IndexOf('E', StringComparison.Ordinal);
        int exponent = e < 0 ? 0 : int.Parse(shortest.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        string mantissa = e < 0 ? shortest : shortest[..e];
        int point = mantissa.IndexOf('.', StringComparison.Ordinal);
        string all = point < 0 ? mantissa : string.Concat(mantissa.AsSpan(0, point), mantissa.AsSpan(point + 1));
        string significant = all.TrimStart('0');

        // n is the power of ten of the value 0.d1d2...dk.
        int n = (point < 0 ? mantissa.Length : point) - (all.Length - significant.Length) + exponent;
        string digits = significant.TrimEnd('0');
        int k = digits.Length;
        if (k <= n && n <= 21)
        {
            text.Append(digits).Append('0', n - k);
        }
        else if (n is > 0 and <= 21)
        {
            text.Append(digits.AsSpan(0, n)).Append('.').Append(digits.AsSpan(n));
        }
        else if (n is > -6 and <= 0)
        {
            text.Append("0.").Append('0', -n).Append(digits);
        }
        else
        {
            text.Append(digits[0]);
            if (k > 1)
            {
                text.Append('.').Append(digits.AsSpan(1));
            }

            text.Append('e').Append(n > 0 ? "+" : string.Empty).Append((n - 1).ToString(CultureInfo.InvariantCulture));
        }
    }
}
