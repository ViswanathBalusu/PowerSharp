// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Shapes;

/// <summary>
/// Gives a shape element that is kept as raw XML another identity (spec 09 section 6.15, T09.08.06): the <c>id</c> of its first <c>cNvPr</c> and the <c>id</c> of the <c>creationId</c> behind it. Everything
/// else, the relationship references included, stays as it is.
/// </summary>
internal static class PreservedShapeIds
{
    /// <summary>Replaces the identity in the XML of a payload.</summary>
    /// <param name="payload">The element. Its text is well-formed, because it was recorded by an XML reader.</param>
    /// <param name="id">The shape ID.</param>
    /// <param name="creationId">The creation ID, or <see langword="null"/> to keep the one in the text.</param>
    /// <returns>The payload with the new values, or <paramref name="payload"/> itself when it has no <c>cNvPr</c> with an <c>id</c>.</returns>
    public static PreservedPayload Replace(PreservedPayload payload, uint id, Guid? creationId)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Text is not { } text || !TryFindId(text, "cNvPr", 0, out Range shapeId))
        {
            return payload;
        }

        var edits = new List<(int Start, int End, string Value)>(2)
        {
            (shapeId.Start.Value, shapeId.End.Value, id.ToString(CultureInfo.InvariantCulture)),
        };
        if (creationId is { } guid && TryFindId(text, "creationId", shapeId.End.Value, out Range creation))
        {
            edits.Add((creation.Start.Value, creation.End.Value, guid.ToString("B").ToUpperInvariant()));
        }

        var result = new StringBuilder(text.Length + 16);
        int copied = 0;
        foreach ((int start, int end, string value) in edits)
        {
            _ = result.Append(text, copied, start - copied).Append(value);
            copied = end;
        }

        _ = result.Append(text, copied, text.Length - copied);
        var references = new List<PreservedRelationshipReference>(payload.RelationshipReferences.Count);
        foreach (PreservedRelationshipReference reference in payload.RelationshipReferences)
        {
            int delta = 0;
            foreach ((int start, int end, string value) in edits)
            {
                delta += end <= reference.ValueStart ? value.Length - (end - start) : 0;
            }

            references.Add(reference with { ValueStart = reference.ValueStart + delta });
        }

        return PreservedPayload.CreateXml(
            payload.Format,
            payload.Kind,
            payload.Anchor,
            payload.NamespaceUri,
            payload.LocalName,
            result.ToString(),
            payload.Prefix,
            payload.Namespaces,
            payload.Mce,
            references,
            payload.ExtensionUri);
    }

    // The value of the attribute id of the first element with the local name whose start tag begins at the position or later.
    private static bool TryFindId(string text, string localName, int position, out Range value)
    {
        value = default;
        while ((position = text.IndexOf('<', position)) >= 0)
        {
            ReadOnlySpan<char> rest = text.AsSpan(position);
            string? terminator = rest.StartsWith("<!--", StringComparison.Ordinal) ? "-->"
                : rest.StartsWith("<![CDATA[", StringComparison.Ordinal) ? "]]>"
                : rest.StartsWith("<?", StringComparison.Ordinal) ? "?>"
                : rest.StartsWith("</", StringComparison.Ordinal) ? ">"
                : null;
            if (terminator is not null)
            {
                int end = text.IndexOf(terminator, position, StringComparison.Ordinal);
                if (end < 0)
                {
                    return false;
                }

                position = end + terminator.Length;
                continue;
            }

            int nameStart = position + 1;
            position = SkipName(text, nameStart);
            ReadOnlySpan<char> name = text.AsSpan(nameStart, position - nameStart);
            bool matches = name[(name.IndexOf(':') + 1)..].SequenceEqual(localName);
            if (TryReadId(text, ref position, out Range id) && matches)
            {
                value = id;
                return true;
            }
        }

        return false;
    }

    // Reads the attributes of a start tag to its end and gives the value of the one without a prefix that is named id.
    private static bool TryReadId(string text, ref int position, out Range value)
    {
        value = default;
        bool found = false;
        while (position < text.Length && text[position] != '>')
        {
            if (text[position] == '/' || char.IsWhiteSpace(text[position]))
            {
                position++;
                continue;
            }

            int nameStart = position;
            position = SkipName(text, position);
            bool isId = text.AsSpan(nameStart, position - nameStart).SequenceEqual("id");
            int open = text.AsSpan(position).IndexOfAny('"', '\'');
            int close = open < 0 ? -1 : text.IndexOf(text[position + open], position + open + 1);
            if (close < 0)
            {
                position = text.Length;
                return found;
            }

            if (isId)
            {
                value = new Range(position + open + 1, close);
                found = true;
            }

            position = close + 1;
        }

        return found;
    }

    private static int SkipName(string text, int position)
    {
        while (position < text.Length && text[position] is not ('>' or '/' or '=') && !char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        return position;
    }
}
