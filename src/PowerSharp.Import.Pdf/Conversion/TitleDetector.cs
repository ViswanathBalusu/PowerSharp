// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>Finds the title of a page (spec 31 section 6.7, T31.21.06): the first one of the structure, else the text that is large and near the top.</summary>
internal static class TitleDetector
{
    private const double TopPart = 0.3;
    private const double MinRatio = 1.3;
    private const int MaxLines = 3;

    /// <summary>Finds the title.</summary>
    /// <param name="items">The text of the page in reading order.</param>
    /// <param name="page">The part of the slide that shows the page, in points.</param>
    /// <returns>The text box, or <see langword="null"/> when the page has no title.</returns>
    public static TextItem? Find(IReadOnlyList<TextItem> items, PdfRectangle page)
    {
        ArgumentNullException.ThrowIfNull(items);
        TextItem[] texts = [.. items.Where(IsText)];
        if (Array.Find(texts, static item => IsTitle(item.Block!.Paragraphs[0].Element)) is { } tagged)
        {
            return tagged;
        }

        double end = page.Y0 + (TopPart * page.Height);
        TextItem? best = texts.Where(item => (item.Bounds.Y0 + item.Bounds.Y1) / 2 <= end && item.Block!.Lines.Count() <= MaxLines)
            .OrderByDescending(GetSize).ThenBy(static item => item.Bounds.Y0).FirstOrDefault();
        double[] body = [.. items.Where(item => !ReferenceEquals(item, best)).Where(static item => item.Block is { Frame.IsInvisible: false })
            .SelectMany(static item => item.Block!.Lines).Select(static line => line.Size).Order()];
        return best is not null && body.Length != 0 && GetSize(best) >= MinRatio * body[body.Length / 2] ? best : null;
    }

    /// <summary>Tells whether an item is upright text that the page shows and that is not an artifact.</summary>
    /// <param name="item">The item.</param>
    /// <returns><see langword="true"/> when it can be a title or a body.</returns>
    public static bool IsText(TextItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Block is { Frame: { Angle: 0, IsVertical: false, IsInvisible: false } } block
            && !block.Lines.All(static line => line.Glyphs.All(static glyph => glyph.IsSpace || glyph.Mark.IsArtifact));
    }

    private static bool IsTitle(StructureElement? element)
    {
        return element is { Kind: StructureKind.Title } or { Kind: StructureKind.Heading, Level: 1 };
    }

    private static double GetSize(TextItem item)
    {
        return item.Block!.Lines.Max(static line => line.Size);
    }
}
