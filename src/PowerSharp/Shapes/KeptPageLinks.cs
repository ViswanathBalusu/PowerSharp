// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PowerSharp.Shapes;

/// <summary>
/// Turns the links to slides and custom shows inside kept XML into links that do nothing, for shapes that are imported into another presentation (spec 09 FR-SHP-254, FR-DOM-284). The slide does not come along,
/// the number of a custom show may be that of another show there, and PowerPoint does not open a file with a slide link that has no relationship.
/// </summary>
/// <remarks>The text is that of elements that were read, so it is well-formed. Everything outside the changed values stays as it is, character for character.</remarks>
internal static partial class KeptPageLinks
{
    private const string CustomShowValue = "ppaction://customshow";

    /// <summary>Drops the links of raw XML.</summary>
    /// <param name="xml">The XML.</param>
    /// <returns>The XML; <paramref name="xml"/> itself when it has no such link.</returns>
    public static string Drop(string xml)
    {
        List<(int Start, int Length, string Text)> edits = FindEdits(xml);
        for (int i = edits.Count - 1; i >= 0; i--)
        {
            (int start, int length, string text) = edits[i];
            xml = string.Concat(xml.AsSpan(0, start), text, xml.AsSpan(start + length));
        }

        return xml;
    }

    /// <summary>Drops the links of a payload.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The payload; <paramref name="payload"/> itself when it has no such link.</returns>
    public static PreservedPayload Drop(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Text is not { } text || FindEdits(text) is not { Count: > 0 } edits)
        {
            return payload;
        }

        var references = new List<PreservedRelationshipReference>();
        foreach (PreservedRelationshipReference reference in payload.RelationshipReferences)
        {
            int delta = 0;
            int length = reference.ValueLength;
            foreach ((int start, int removed, string added) in edits)
            {
                if (start == reference.ValueStart)
                {
                    length = added.Length;
                }
                else if (start < reference.ValueStart)
                {
                    delta += added.Length - removed;
                }
            }

            // An empty value names no relationship.
            if (length > 0)
            {
                references.Add(reference with { ValueStart = reference.ValueStart + delta, ValueLength = length });
            }
        }

        return PreservedPayload.CreateXml(
            payload.Format,
            payload.Kind,
            payload.Anchor,
            payload.NamespaceUri,
            payload.LocalName,
            Drop(text),
            payload.Prefix,
            payload.Namespaces,
            payload.Mce,
            references,
            payload.ExtensionUri);
    }

    private static List<(int Start, int Length, string Text)> FindEdits(string xml)
    {
        var edits = new List<(int Start, int Length, string Text)>();
        if (!xml.Contains(PpActionUri.SlideJumpValue, StringComparison.OrdinalIgnoreCase) && !xml.Contains(CustomShowValue, StringComparison.OrdinalIgnoreCase))
        {
            return edits;
        }

        foreach (Match link in LinkPattern().Matches(xml))
        {
            Group? action = null;
            Group? id = null;
            foreach (Match attribute in AttributePattern().Matches(link.Value))
            {
                Group value = attribute.Groups["value"];
                switch (attribute.Groups["name"].Value)
                {
                    case "action":
                        action = value;
                        break;
                    case { } name when name.EndsWith(":id", StringComparison.Ordinal):
                        id = value;
                        break;
                    default:
                        break;
                }
            }

            if (action is null
                || (!action.Value.StartsWith(PpActionUri.SlideJumpValue, StringComparison.OrdinalIgnoreCase) && !action.Value.StartsWith(CustomShowValue, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            edits.Add((link.Index + action.Index, action.Length, PpActionUri.NoActionValue));
            if (id is { Length: > 0 })
            {
                edits.Add((link.Index + id.Index, id.Length, string.Empty));
            }
        }

        edits.Sort(static (left, right) => left.Start.CompareTo(right.Start));
        return edits;
    }

    // A start tag of CT_Hyperlink (ISO/IEC 29500-1, 21.1.2.3.5 and 20.1.2.2.23); a value may hold ">".
    [GeneratedRegex("""<(?:[^\s<>/:]+:)?hlink(?:Click|Hover|MouseOver)(?:[^<>"']|"[^"]*"|'[^']*')*>""", RegexOptions.CultureInvariant)]
    private static partial Regex LinkPattern();

    [GeneratedRegex("""\s(?<name>[^\s=<>"'/]+)\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)')""", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex AttributePattern();
}
