// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>
/// Tells which relationships of the part a <see cref="Theme"/> or a <see cref="ThemeOverride"/> refers to (<c>r:embed</c> of an <c>a:blip</c> in a style entry, say), so that
/// the save of the part keeps those relationships and drops the others (spec 21 section 6.5, FR-PPTX-108, FR-PPTX-069).
/// </summary>
/// <remarks>
/// The references are the ones that the reader recorded in the preserved payloads of the nodes of the theme (<see cref="PowerSharp.PreservedPayload.RelationshipReferences"/>), which
/// are the only places where the content of a theme part can name a relationship: the style entries, the object defaults, the preserved extensions and the other unknown
/// content. Every payload of every node that the part writer visits is looked at, whether the writer would place it in a gap, an extension list or an attribute list, so the set
/// is never smaller than what the writer writes; a payload whose anchor the writer would leave out can only add an identifier, and keeping a relationship that nothing uses is harmless.
/// </remarks>
internal static class ThemeRelationshipReferences
{
    /// <summary>Gets the identifiers, as read, of the relationships that the content of a theme refers to.</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The identifiers, compared ordinally.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="theme"/> is <see langword="null"/>.</exception>
    public static HashSet<string> Of(Theme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModelNode node in ThemeNodes.Of(theme))
        {
            AddNode(ids, node);
        }

        return ids;
    }

    /// <summary>Gets the identifiers, as read, of the relationships that the content of a theme override refers to.</summary>
    /// <param name="themeOverride">The override.</param>
    /// <returns>The identifiers, compared ordinally.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="themeOverride"/> is <see langword="null"/>.</exception>
    public static HashSet<string> Of(ThemeOverride themeOverride)
    {
        ArgumentNullException.ThrowIfNull(themeOverride);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModelNode node in ThemeNodes.Of(themeOverride))
        {
            AddNode(ids, node);
        }

        return ids;
    }

    /// <summary>Gets the identifiers, as read, of the relationships that the payloads of one node of a theme or an override refer to, in the order of the payloads.</summary>
    /// <param name="node">The node (<see cref="ThemeNodes"/>).</param>
    /// <returns>The identifiers, each once.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public static List<string> OfNode(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var ordered = new List<string>();
        foreach (PreservedPayload payload in ThemeNodes.PayloadsOf(node))
        {
            foreach (PreservedRelationshipReference reference in payload.RelationshipReferences)
            {
                string id = payload.GetRelationshipId(reference);
                if (ids.Add(id))
                {
                    ordered.Add(id);
                }
            }
        }

        return ordered;
    }

    private static void AddNode(HashSet<string> ids, ModelNode node)
    {
        foreach (PreservedPayload payload in ThemeNodes.PayloadsOf(node))
        {
            foreach (PreservedRelationshipReference reference in payload.RelationshipReferences)
            {
                _ = ids.Add(payload.GetRelationshipId(reference));
            }
        }
    }
}
