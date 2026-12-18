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
        AddNode(ids, theme);
        AddColors(ids, theme.Colors);
        AddFonts(ids, theme.Fonts);
        AddFormats(ids, theme.Formats);
        ObjectDefaults defaults = theme.ObjectDefaults;
        AddNode(ids, defaults);
        AddPayload(ids, defaults.Shape);
        AddPayload(ids, defaults.Line);
        AddPayload(ids, defaults.Text);
        foreach (ExtraColorScheme variant in theme.ExtraColorSchemes)
        {
            AddNode(ids, variant);
            AddColors(ids, variant.Colors);
        }

        AddNode(ids, theme.CustomColors);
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
        AddNode(ids, themeOverride);
        if (themeOverride.Colors is { } colors)
        {
            AddColors(ids, colors);
        }

        if (themeOverride.Fonts is { } fonts)
        {
            AddFonts(ids, fonts);
        }

        if (themeOverride.Formats is { } formats)
        {
            AddFormats(ids, formats);
        }

        return ids;
    }

    private static void AddColors(HashSet<string> ids, ColorScheme scheme)
    {
        AddNode(ids, scheme);
    }

    private static void AddFonts(HashSet<string> ids, FontScheme scheme)
    {
        AddNode(ids, scheme);
        AddNode(ids, scheme.Major);
        AddNode(ids, scheme.Minor);
    }

    private static void AddFormats(HashSet<string> ids, FormatScheme scheme)
    {
        AddNode(ids, scheme);
        AddEntries(ids, scheme.FillStyles);
        AddEntries(ids, scheme.LineStyles);
        AddEntries(ids, scheme.EffectStyles);
        AddEntries(ids, scheme.BackgroundFillStyles);
    }

    private static void AddEntries(HashSet<string> ids, IReadOnlyList<PreservedPayload> entries)
    {
        foreach (PreservedPayload entry in entries)
        {
            AddPayload(ids, entry);
        }
    }

    private static void AddNode(HashSet<string> ids, ModelNode node)
    {
        if (node.PreservedOrNull is not { Count: > 0 } preserved)
        {
            return;
        }

        foreach (PreservedPayload payload in preserved)
        {
            AddPayload(ids, payload);
        }
    }

    private static void AddPayload(HashSet<string> ids, PreservedPayload? payload)
    {
        if (payload is null)
        {
            return;
        }

        foreach (PreservedRelationshipReference reference in payload.RelationshipReferences)
        {
            _ = ids.Add(payload.GetRelationshipId(reference));
        }
    }
}
