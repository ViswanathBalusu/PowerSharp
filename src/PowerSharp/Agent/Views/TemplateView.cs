// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// What a template or deck offers for generation (spec 38 section 5.2, FR-AIX-020): the slide size, the theme colors and fonts of each
/// master, and the layouts with their placeholders. Made by <see cref="TemplateViewBuilder.DescribeTemplate"/>; it holds no reference to
/// the model. The same presentation always gives the same view.
/// </summary>
public sealed record TemplateView
{
    /// <summary>Gets the size of the slides.</summary>
    public required TemplateSlideSize SlideSize { get; init; }

    /// <summary>Gets the theme of each slide master, in master order.</summary>
    public required IReadOnlyList<TemplateTheme> Themes { get; init; }

    /// <summary>Gets the layouts, in master and layout order.</summary>
    public IReadOnlyList<TemplateLayout> Layouts { get; init; } = [];

    /// <summary>
    /// Returns the view as compact JSON of the schema template-view (FR-AIX-122). The same view always gives the same text, independent of culture and
    /// platform; characters are escaped as in <see cref="DeckView.ToJson"/>.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return TemplateViewWriter.ToJson(this);
    }

    /// <summary>
    /// Writes the view as a compact outline for a prompt: refs in brackets, and the names and typefaces of the document inside
    /// <c>&lt;document_content&gt;</c> tags with <c>&lt;</c>, control and bidirectional characters escaped, as in <see cref="DeckView.ToPromptText"/>.
    /// </summary>
    /// <returns>The text; the same view gives the same text.</returns>
    public string ToPromptText()
    {
        return TemplateViewWriter.ToPromptText(this);
    }
}

/// <summary>The size of the slides.</summary>
/// <param name="WidthEmu">The width in EMU.</param>
/// <param name="HeightEmu">The height in EMU.</param>
/// <param name="Preset">The preset token, such as <c>widescreen</c> or <c>custom</c>, as a <see cref="DeckView"/> writes it.</param>
/// <param name="Orientation"><c>landscape</c> or <c>portrait</c>.</param>
public sealed record TemplateSlideSize(long WidthEmu, long HeightEmu, string Preset, string Orientation);

/// <summary>The colors and fonts that a slide master gives to its layouts and slides.</summary>
public sealed record TemplateTheme
{
    /// <summary>Gets the ref of the master.</summary>
    public required ElementRef Master { get; init; }

    /// <summary>Gets the name of the theme; document text.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the twelve theme colors, in the order of <see cref="ThemeColorSlot"/>.</summary>
    public required IReadOnlyList<TemplateColor> Colors { get; init; }

    /// <summary>Gets the heading fonts.</summary>
    public required TemplateFonts Major { get; init; }

    /// <summary>Gets the body fonts.</summary>
    public required TemplateFonts Minor { get; init; }

    /// <summary>Gets the color variants of the theme, in the order in which applyColorVariant counts them.</summary>
    public IReadOnlyList<TemplateColorVariant> Variants { get; init; } = [];
}

/// <summary>A theme color.</summary>
/// <param name="Slot">The slot.</param>
/// <param name="Hex">The color as <c>#RRGGBB</c>.</param>
public sealed record TemplateColor(ThemeColorSlot Slot, string Hex);

/// <summary>The typefaces of the heading or body font of a theme; document text.</summary>
/// <param name="Latin">The Latin typeface.</param>
/// <param name="EastAsian">The East Asian typeface, or empty.</param>
/// <param name="ComplexScript">The complex script typeface, or empty.</param>
public sealed record TemplateFonts(string Latin, string EastAsian, string ComplexScript);

/// <summary>A slide layout that a generator can use.</summary>
public sealed record TemplateLayout
{
    /// <summary>Gets the ref of the layout.</summary>
    public required ElementRef Ref { get; init; }

    /// <summary>Gets the name; document text.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the type of the layout.</summary>
    public required SlideLayoutType Type { get; init; }

    /// <summary>Gets the placeholders.</summary>
    public required IReadOnlyList<TemplatePlaceholder> Placeholders { get; init; }

    /// <summary>Gets what the layout is good for, or <see langword="null"/> when it is not known (FR-AIX-121).</summary>
    public SlideKind? Hint { get; init; }
}

/// <summary>A placeholder of a layout.</summary>
public sealed record TemplatePlaceholder
{
    /// <summary>Gets the role.</summary>
    public required PlaceholderType Role { get; init; }

    /// <summary>Gets the placeholder index.</summary>
    public required uint Index { get; init; }

    /// <summary>Gets the effective bounds, or <see langword="null"/> when none are inherited.</summary>
    public Rect2D? Bounds { get; init; }

    /// <summary>Gets the custom prompt of the layout placeholder, or <see langword="null"/> when it has the standard one; document text.</summary>
    public string? Prompt { get; init; }

    /// <summary>Gets the effective default font size in points, or <see langword="null"/> for a placeholder without text.</summary>
    public double? FontSizePoints { get; init; }

    /// <summary>Gets the estimated number of characters that fit at that size, or <see langword="null"/> when not estimated (FR-AIX-120).</summary>
    public int? CapacityCharacters { get; init; }

    /// <summary>Gets the estimated number of lines that fit at that size, or <see langword="null"/> when not estimated.</summary>
    public int? CapacityLines { get; init; }
}
