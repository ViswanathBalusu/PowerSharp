// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Fonts;

/// <summary>A stretch of text of a presentation and the font that draws it.</summary>
/// <param name="Body">The text body.</param>
/// <param name="Use">The text with its face.</param>
/// <param name="Ref">The run, or the paragraph for the label of its bullet; <see langword="null"/> when it has no ref.</param>
internal readonly record struct DeckFontUse(TextBody Body, FontUse Use, ElementRef? Ref)
{
    /// <summary>Lists the text that slides show: that of their shapes and cells, then that of the shapes of their layouts and masters that are no placeholders.</summary>
    /// <param name="slides">The slides.</param>
    /// <param name="fonts">The fonts.</param>
    /// <param name="cancellationToken">Cancels the walk between bodies.</param>
    internal static IEnumerable<DeckFontUse> Of(IEnumerable<Slide> slides, IFontProvider fonts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(fonts);
        var pages = new HashSet<SlideBase>(ReferenceEqualityComparer.Instance);
        var shared = new List<SlideBase>();
        foreach (Slide slide in slides)
        {
            foreach (DeckFontUse use in OfPage(slide, fonts, cancellationToken))
            {
                yield return use;
            }

            foreach (SlideBase? page in (SlideBase?[])[slide.Layout, slide.Layout?.Master])
            {
                if (page is not null && pages.Add(page))
                {
                    shared.Add(page);
                }
            }
        }

        foreach (SlideBase page in shared)
        {
            foreach (DeckFontUse use in OfPage(page, fonts, cancellationToken))
            {
                yield return use;
            }
        }
    }

    /// <summary>Lists the text of one body.</summary>
    internal static IEnumerable<DeckFontUse> Of(TextBody body, IFontProvider fonts, TextLayoutInputBuilder? builder = null)
    {
        // Which font draws a character does not depend on the size of the area.
        TextLayoutInput input = (builder ?? new TextLayoutInputBuilder()).Build(body, default(SizeF));
        TextRefs? refs = null;
        foreach (FontUse use in FontUse.Of(input, fonts))
        {
            refs ??= new TextRefs(body, input);
            yield return new DeckFontUse(body, use, refs.Get(use.ParagraphIndex, use.IsBullet ? -1 : use.Item.InlineIndex));
        }
    }

    /// <summary>Lists the text bodies of a page that show text; of a layout or master without the placeholders, whose prompts no slide shows.</summary>
    internal static IEnumerable<TextBody> GetBodies(SlideBase page)
    {
        foreach (Shape shape in page.Shapes.Shapes.Count > 0 ? page.Shapes.Descendants() : [])
        {
            if (page is not Slide && shape.Placeholder is not null)
            {
                continue;
            }

            if (shape is Table table)
            {
                foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
                {
                    if (cell.TextBody is { } text && !cell.IsHorizontalContinuation && !cell.IsVerticalContinuation)
                    {
                        yield return text;
                    }
                }
            }
            else if (shape is ITextBodyOwner { TextBody: { } body })
            {
                yield return body;
            }
        }
    }

    private static IEnumerable<DeckFontUse> OfPage(SlideBase page, IFontProvider fonts, CancellationToken cancellationToken)
    {
        var builder = new TextLayoutInputBuilder();
        foreach (TextBody body in GetBodies(page))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (DeckFontUse use in Of(body, fonts, builder))
            {
                yield return use;
            }
        }
    }
}
