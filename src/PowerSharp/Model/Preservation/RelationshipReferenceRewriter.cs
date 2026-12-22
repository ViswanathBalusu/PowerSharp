// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp;

/// <summary>
/// Rewrites the relationship IDs inside <see cref="PreservedPayload"/> text when a node is cloned into another part, whose
/// relationships have other IDs (T01.05.02, FR-ARC-020, spec 01 section 6.4).
/// </summary>
/// <remarks>
/// <para>
/// The rewriter touches only the places that the reader recorded in <see cref="PreservedPayload.RelationshipReferences"/>
/// (<c>r:id</c>, <c>r:embed</c>, <c>r:link</c>, <c>r:pict</c>, <c>r:href</c> and any other attribute the reader recorded). It
/// never searches the text, so an ID that also occurs in element text, in another attribute or in a comment stays as it is.
/// Everything outside the recorded ranges is copied unchanged, character for character, and the result is the same for the
/// same input (no hash order, no culture).
/// </para>
/// <para>
/// A recorded value is compared as the raw characters between the quotes; relationship IDs are <c>xsd:ID</c> values and
/// carry no entity references. A replacement in element text is escaped for the quote character that surrounds the value
/// (<c>&amp;</c>, <c>&lt;</c> and the quote itself), so the text stays well-formed XML whatever the new ID contains; the text
/// of an attribute payload is the attribute value itself and takes the new ID as it is.
/// </para>
/// <para>
/// A payload is immutable, so a payload without a mapped reference is returned as it is: the clone shares it. Otherwise the
/// result is a new payload that has the same format, kind, anchor, names, namespaces and MCE context, the rewritten text,
/// and recorded references moved to their new positions. A binary payload holds no references and is always returned as it is.
/// </para>
/// </remarks>
internal static class RelationshipReferenceRewriter
{
    /// <summary>Rewrites the recorded relationship IDs of a payload through a mapping.</summary>
    /// <param name="payload">The payload to clone.</param>
    /// <param name="mapping">The new ID by old ID; an ID that is not in it stays unchanged.</param>
    /// <returns><paramref name="payload"/> when no reference changes, otherwise a new payload with the new IDs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> or <paramref name="mapping"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A new ID is empty.</exception>
    internal static PreservedPayload Remap(PreservedPayload payload, IReadOnlyDictionary<string, string> mapping)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(mapping);
        return Remap(payload, oldId => mapping.TryGetValue(oldId, out string? newId) ? newId : null);
    }

    /// <summary>Rewrites the recorded relationship IDs of a payload through a function.</summary>
    /// <param name="payload">The payload to clone.</param>
    /// <param name="map">Returns the new ID for an old ID, or <see langword="null"/> to keep the old one. It is called once per recorded reference, in text order.</param>
    /// <returns><paramref name="payload"/> when no reference changes, otherwise a new payload with the new IDs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> or <paramref name="map"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="map"/> returned an empty ID for one that is not empty.</exception>
    internal static PreservedPayload Remap(PreservedPayload payload, Func<string, string?> map)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(map);
        string? text = payload.Text;
        IReadOnlyList<PreservedRelationshipReference> references = payload.RelationshipReferences;
        if (text is null || references.Count == 0)
        {
            return payload;
        }

        StringBuilder? result = null;
        List<PreservedRelationshipReference>? moved = null;
        int copied = 0;
        int delta = 0;
        for (int i = 0; i < references.Count; i++)
        {
            PreservedRelationshipReference reference = references[i];
            string oldId = payload.GetRelationshipId(reference);
            string? newId = map(oldId);
            if (newId is { Length: 0 } && oldId.Length > 0)
            {
                throw new ArgumentException("A relationship ID must not be empty.", nameof(map));
            }

            if (newId is null || string.Equals(newId, oldId, StringComparison.Ordinal))
            {
                if (result is not null)
                {
                    moved!.Add(reference with { ValueStart = reference.ValueStart + delta });
                }

                continue;
            }

            if (result is null)
            {
                result = new StringBuilder(text.Length + 16);
                moved = new List<PreservedRelationshipReference>(references.Count);
                for (int j = 0; j < i; j++)
                {
                    moved.Add(references[j]);
                }
            }

            string escaped = payload.Kind == PreservedKind.Attribute ? newId : Escape(newId, QuoteBefore(text, reference.ValueStart));
            result.Append(text, copied, reference.ValueStart - copied);
            result.Append(escaped);
            copied = reference.ValueStart + reference.ValueLength;
            moved!.Add(new PreservedRelationshipReference(reference.AttributeName, reference.ValueStart + delta, escaped.Length));
            delta += escaped.Length - reference.ValueLength;
        }

        if (result is null)
        {
            return payload;
        }

        result.Append(text, copied, text.Length - copied);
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
            moved,
            payload.ExtensionUri);
    }

    // The quote character that surrounds the value starting at the position; a double quote when the text shows none.
    private static char QuoteBefore(string text, int valueStart)
    {
        return valueStart > 0 && text[valueStart - 1] == '\'' ? '\'' : '"';
    }

    // Escapes what cannot stand in an attribute value written with the given quote.
    private static string Escape(string value, char quote)
    {
        StringBuilder? builder = null;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            string? replacement = c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '\n' => "&#xA;",
                '\r' => "&#xD;",
                '\t' => "&#x9;",
                _ when c == quote => quote == '"' ? "&quot;" : "&apos;",
                _ => null,
            };

            if (replacement is null)
            {
                builder?.Append(c);
                continue;
            }

            builder ??= new StringBuilder(value.Length + 8).Append(value, 0, i);
            builder.Append(replacement);
        }

        return builder is null ? value : builder.ToString();
    }
}
