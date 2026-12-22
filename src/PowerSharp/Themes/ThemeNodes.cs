// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Themes;

/// <summary>
/// The nodes of a theme or a theme override that can hold preserved content, and the payloads each of them holds: the places where the content of a theme part
/// can name a relationship (spec 08 section 5.1, FR-PPTX-108). The save of a theme part, the load of its relationships and the carrying of their targets
/// (<see cref="ThemeRelationshipTargets"/>) all walk the same nodes.
/// </summary>
internal static class ThemeNodes
{
    /// <summary>Lists the nodes of a theme that can hold preserved content, the theme first.</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The nodes, in a fixed order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="theme"/> is <see langword="null"/>.</exception>
    internal static IEnumerable<ModelNode> Of(Theme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        yield return theme;
        yield return theme.Colors;
        foreach (ModelNode node in FontNodes(theme.Fonts))
        {
            yield return node;
        }

        yield return theme.Formats;
        yield return theme.ObjectDefaults;
        foreach (ExtraColorScheme variant in theme.ExtraColorSchemes)
        {
            yield return variant;
            yield return variant.Colors;
        }

        yield return theme.CustomColors;
    }

    /// <summary>Lists the nodes of a theme override that can hold preserved content, the override first.</summary>
    /// <param name="themeOverride">The override.</param>
    /// <returns>The nodes, in a fixed order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="themeOverride"/> is <see langword="null"/>.</exception>
    internal static IEnumerable<ModelNode> Of(ThemeOverride themeOverride)
    {
        ArgumentNullException.ThrowIfNull(themeOverride);
        yield return themeOverride;
        if (themeOverride.Colors is { } colors)
        {
            yield return colors;
        }

        if (themeOverride.Fonts is { } fonts)
        {
            foreach (ModelNode node in FontNodes(fonts))
            {
                yield return node;
            }
        }

        if (themeOverride.Formats is { } formats)
        {
            yield return formats;
        }
    }

    /// <summary>
    /// Lists the payloads a node holds: its preserved content, and for a format scheme the entries of its four style lists and for the object defaults the three
    /// defaults, which are payloads too.
    /// </summary>
    /// <param name="node">A node of <see cref="Of(Theme)"/> or <see cref="Of(ThemeOverride)"/>.</param>
    /// <returns>The payloads.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    internal static IEnumerable<PreservedPayload> PayloadsOf(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.PreservedOrNull is { Count: > 0 } preserved)
        {
            foreach (PreservedPayload payload in preserved)
            {
                yield return payload;
            }
        }

        switch (node)
        {
            case FormatScheme formats:
                foreach (IReadOnlyList<PreservedPayload> list in new[]
                {
                    formats.Entries(FormatStyleList.Fill), formats.Entries(FormatStyleList.Line),
                    formats.Entries(FormatStyleList.Effect), formats.Entries(FormatStyleList.BackgroundFill),
                })
                {
                    foreach (PreservedPayload entry in list)
                    {
                        yield return entry;
                    }
                }

                break;
            case ObjectDefaults defaults:
                foreach (PreservedPayload? payload in new[] { defaults.Shape, defaults.Line, defaults.Text })
                {
                    if (payload is not null)
                    {
                        yield return payload;
                    }
                }

                break;
        }
    }

    private static IEnumerable<ModelNode> FontNodes(FontScheme fonts)
    {
        yield return fonts;
        yield return fonts.Major;
        yield return fonts.Minor;
    }
}
