// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The detail levels of a <see cref="DeckView"/> (spec 38 section 5.1, FR-AIX-010). Each level adds fields to the levels before it, so a
/// field declared at <see cref="Layout"/> appears in <see cref="Layout"/>, <see cref="Style"/> and <see cref="Full"/> views.
/// </summary>
/// <remarks>In JSON a level is its camelCase name: <c>outline</c>, <c>content</c>, <c>layout</c>, <c>style</c>, <c>full</c>.</remarks>
public enum DetailLevel
{
    /// <summary>Deck title, slide size, slide count, sections and, per slide, ref, index, layout name, title text and hidden flag.</summary>
    Outline = 0,

    /// <summary>All text by placeholder role, notes, tables, chart data summaries, SmartArt node trees, alt text, hyperlinks and comments.</summary>
    Content = 1,

    /// <summary>Bounds, rotation, z-order, placeholder type and index, group structure, text overflow and autofit state.</summary>
    Layout = 2,

    /// <summary>Effective fonts, sizes, colours, fills, lines, alignment and bullets.</summary>
    Style = 3,

    /// <summary>Animation and transition summaries, preserved-content markers, custom data and tags.</summary>
    Full = 4,
}
