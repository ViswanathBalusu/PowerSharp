// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;

namespace PowerSharp.Import.Html;

/// <summary>One item of the flow of a document (spec 31 section 6.10): a paragraph, a table or a picture.</summary>
internal abstract class HtmlBlock
{
}

/// <summary>The content and the block formatting of one paragraph.</summary>
internal sealed class HtmlTextBlock : HtmlBlock
{
    /// <summary>Gets the text and the line breaks.</summary>
    internal required IReadOnlyList<HtmlInline> Items { get; init; }

    /// <summary>Gets the formatting of the block element, which an empty paragraph has.</summary>
    internal required InlineFormat Format { get; init; }

    /// <summary>Gets the level of the heading, 1 to 6, or 0 for other text.</summary>
    internal int HeadingLevel { get; init; }

    /// <summary>Gets the formatting of the heading element, or <see langword="null"/> for other text.</summary>
    internal ComputedStyle? HeadingStyle { get; init; }

    /// <summary>Gets the number of lists around the paragraph.</summary>
    internal int ListDepth { get; init; }

    /// <summary>Gets the marker of the list item that starts with the paragraph, or <see langword="null"/>.</summary>
    internal ListMarker? Marker { get; init; }

    /// <summary>Gets the sum of the left margins and padding in points, or <see langword="null"/> when none is declared.</summary>
    internal double? MarginLeft { get; init; }

    /// <summary>Gets the direction that all of the text has (<c>bdo</c>), or <see langword="null"/>.</summary>
    internal TextDirection? Override { get; init; }

    /// <summary>Gets or sets the space before the paragraph in points, or <see langword="null"/> when none is declared.</summary>
    internal double? SpaceBefore { get; set; }

    /// <summary>Gets or sets the space after the paragraph in points, or <see langword="null"/> when none is declared.</summary>
    internal double? SpaceAfter { get; set; }

    /// <summary>Gets the text, with a line feed for each line break.</summary>
    internal string Text => field ??= Items is [var only] ? only.Text ?? "\n" : string.Concat(Items.Select(static item => item.Text ?? "\n"));

    /// <summary>Makes a paragraph with the formatting of this one and other content.</summary>
    /// <param name="items">The content.</param>
    /// <param name="isStart">Whether it is the start of the paragraph, which has the marker and the space before it.</param>
    /// <param name="isEnd">Whether it is the end, which has the space after it.</param>
    /// <returns>The paragraph.</returns>
    internal HtmlTextBlock With(IReadOnlyList<HtmlInline> items, bool isStart, bool isEnd)
    {
        return new HtmlTextBlock
        {
            Items = items,
            Format = Format,
            HeadingLevel = HeadingLevel,
            HeadingStyle = HeadingStyle,
            ListDepth = ListDepth,
            Marker = isStart ? Marker : null,
            MarginLeft = MarginLeft,
            Override = Override,
            SpaceBefore = isStart ? SpaceBefore : null,
            SpaceAfter = isEnd ? SpaceAfter : null,
        };
    }
}

/// <summary>A table that becomes a shape.</summary>
/// <param name="table">The <c>table</c> element.</param>
/// <param name="grid">Its cells.</param>
internal sealed class HtmlTableBlock(HtmlNode table, TableGrid grid) : HtmlBlock
{
    /// <summary>Gets the <c>table</c> element.</summary>
    internal HtmlNode Table { get; } = table;

    /// <summary>Gets the cells.</summary>
    internal TableGrid Grid { get; } = grid;
}

/// <summary>An image that becomes a picture.</summary>
internal sealed class HtmlPictureBlock : HtmlBlock
{
    /// <summary>Gets the image, which was loaded and recognized.</summary>
    internal required LoadedImage Image { get; init; }

    /// <summary>Gets the alternative text; empty for a decorative image and <see langword="null"/> when the document has none.</summary>
    internal string? AltText { get; init; }

    /// <summary>Gets the width that the document gives the image, in points.</summary>
    internal CssSize Width { get; init; }

    /// <summary>Gets the height that the document gives the image, in points.</summary>
    internal CssSize Height { get; init; }

    /// <summary>Gets the link of the image, or <see langword="null"/>.</summary>
    internal Hyperlink? Link { get; init; }

    /// <summary>Gets or sets the paragraphs of the <c>figcaption</c>.</summary>
    internal IReadOnlyList<HtmlTextBlock> Caption { get; set; } = [];
}

/// <summary>The marker of a list item.</summary>
/// <param name="Bullet">The bullet or the numbering.</param>
/// <param name="Font">The font of the bullet, or <see langword="null"/>.</param>
/// <param name="Number">The number of the item, for automatic numbering.</param>
/// <param name="Sequence">What the items that count on have in common, or <see langword="null"/> for a bullet.</param>
internal sealed record ListMarker(Bullet Bullet, TextFont? Font, int Number = 0, object? Sequence = null);
