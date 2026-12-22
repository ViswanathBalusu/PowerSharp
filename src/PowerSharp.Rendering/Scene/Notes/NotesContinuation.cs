// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Notes that do not fit into their placeholder.</summary>
/// <param name="First">The text in the width of the placeholder.</param>
/// <param name="FirstLines">The number of its lines on the notes page of the slide.</param>
/// <param name="Rest">The text after them in the width of the further pages.</param>
/// <param name="Parts">The lines of <paramref name="Rest"/> on each further page.</param>
internal sealed record NotesFlow(TextLayout First, int FirstLines, TextLayout Rest, IReadOnlyList<NotesPart> Parts);

/// <summary>Continues notes that are longer than their placeholder on further pages (FR-SCN-283, spec 24 section 6.12).</summary>
/// <remarks>
/// Measured in PowerPoint: the first page has the lines that fit into the placeholder. The others follow on pages with the graphics of the notes master, the page number
/// of the slide and nothing else, in a white box that leaves the same margin at every side of the page, wherever the placeholder is and whatever its insets and its fill
/// are. Only its vertical anchor is kept.
/// </remarks>
internal static class NotesContinuation
{
    /// <summary>The distance of the box from the edges of the page in points.</summary>
    internal const float Margin = 54f;

    private static readonly TextBoxSettings s_box = new();

    /// <summary>Divides the notes of a notes page, or gets <see langword="null"/> when they fit or are cut off.</summary>
    /// <param name="element">The shape on the notes page of the slide.</param>
    /// <param name="input">Its text.</param>
    internal static NotesFlow? Create(ElementContext element, TextLayoutInput input)
    {
        PageBuildState page = element.Page;
        if (page.Options.PageLayout is not NotesPageLayout { ContinueLongNotes: true }
            || page.Request.Source is not NotesSlide notes
            || !ReferenceEquals((element.Shape as AutoShape)?.TextBody, notes.NotesText)
            || input.Box is not { VerticalType: LayoutVerticalType.Horizontal, ColumnCount: 1, Warp: null })
        {
            return null;
        }

        TextLayout first = Layout(input with { Box = input.Box with { Anchor = LayoutAnchor.Top, VerticalOverflow = LayoutVerticalOverflow.Overflow } }, page);
        int lines = NotesPagination.Divide(first.Lines, input.TextRectangle.Height - input.Box.InsetTopPt - input.Box.InsetBottomPt)[0].LineCount;
        if (lines >= first.Lines.Count)
        {
            return null;
        }

        SizeF size = PageGeometry.GetSize(page.Request);
        TextLayout rest = Layout(
            input with
            {
                Box = s_box,
                TextRectangle = new SizeF(Math.Max(1, size.Width - (2 * Margin)), Math.Max(1, size.Height - (2 * Margin))),
                Paragraphs = [.. Skip(input.Paragraphs, first.Lines[lines])],
            },
            page);
        int skipped = rest.Lines.TakeWhile(line => line.ParagraphIndex < first.Lines[lines].ParagraphIndex).Count();
        IReadOnlyList<NotesPart> parts = NotesPagination.Divide([.. rest.Lines.Skip(skipped)], size.Height - (2 * Margin) - s_box.InsetTopPt - s_box.InsetBottomPt);
        return new NotesFlow(first, lines, rest, [.. parts.Select(part => part with { FirstLine = part.FirstLine + skipped })]);
    }

    /// <summary>Gets the number of notes pages of a slide.</summary>
    /// <param name="request">The first of them.</param>
    /// <param name="ct">A token that cancels the layout.</param>
    internal static int CountPages(PageBuildRequest request, CancellationToken ct)
    {
        PageBuildState page = new PageBuildState(request, SceneComponents.Default, SceneBuilder.CreateBuilder(request, default, null), ct).Detach();
        try
        {
            return Find(page) is { Flow: { } flow } ? 1 + flow.Parts.Count : 1;
        }
        catch (Exception exception) when (page.IsDrawingFailure(exception))
        {
            // The page reports it when it is drawn.
            return 1;
        }
    }

    /// <summary>Draws a further page.</summary>
    internal static void Compose(PageBuildState page, Action<SlideBase?, PageBuildState> emitInherited, ShapeTreeWalker walker)
    {
        if (page.Request.Source is not NotesSlide notes)
        {
            return;
        }

        emitInherited(notes.ShowMasterShapes ? page.Snapshot.Presentation.NotesMaster : null, page);
        if (Find(page) is { Flow: { } flow } found && page.Request.Page.SubPage - 1 < flow.Parts.Count)
        {
            NotesPart part = flow.Parts[page.Request.Page.SubPage - 1];
            SizeF size = PageGeometry.GetSize(page.Request);
            var area = new RectangleF(Margin, Margin, Math.Max(1, size.Width - (2 * Margin)), Math.Max(1, size.Height - (2 * Margin)));
            float free = Math.Max(0, area.Height - s_box.InsetTopPt - s_box.InsetBottomPt - part.Height);
            float shift = found.Anchor switch
            {
                LayoutAnchor.Center => free / 2,
                LayoutAnchor.Bottom => free,
                _ => 0,
            };
            NotesBodyEmitter.EmitPart(page, found.Shape, area, flow.Rest, part, shift - part.Top, new ColorF(1, 1, 1, 1));
        }

        walker.Walk(notes.Shapes.Shapes.Where(static shape => shape.Placeholder is { Type: PlaceholderType.SlideNumber }), page, skipPlaceholders: false);
    }

    private static (AutoShape Shape, LayoutAnchor Anchor, NotesFlow? Flow)? Find(PageBuildState page)
    {
        if (page.Request.Source is not NotesSlide notes || NotesBodyEmitter.FindShape(notes) is not { TextBody: { } body } shape || !PlaceholderFilter.HasContent(body))
        {
            return null;
        }

        var element = new ElementContext(page, shape);
        var placement = TextBoxPlacement.Of(element);
        TextLayoutInput input = page.TextInputs.Build(body, placement.Size, placement.RotationDegrees);
        return (shape, input.Box.Anchor, Create(element, input));
    }

    private static TextLayout Layout(TextLayoutInput input, PageBuildState page)
    {
        return page.Request.Caches.TextLayouts.GetOrLayout(input, page.Snapshot.Fonts, SessionFonts.LayoutOptions(page.Options), page.CancellationToken);
    }

    /// <summary>Gets the text from the start of a line on. The paragraphs before it stay without text, so that all keep their indexes.</summary>
    private static IEnumerable<LayoutParagraph> Skip(IReadOnlyList<LayoutParagraph> paragraphs, LayoutLine line)
    {
        for (int i = 0; i < paragraphs.Count; i++)
        {
            LayoutParagraph paragraph = paragraphs[i];
            if (i < line.ParagraphIndex)
            {
                yield return paragraph with { Inlines = [], Bullet = null };
                continue;
            }

            if (i > line.ParagraphIndex || line.Start == 0)
            {
                yield return paragraph;
                continue;
            }

            // The rest of a paragraph starts as its second line does.
            var inlines = new List<LayoutInline>();
            foreach (LayoutInline inline in paragraph.Inlines.Where(inline => inline.SourceOffset + inline.SourceLength > line.Start))
            {
                int cut = line.Start - inline.SourceOffset;
                inlines.Add(cut > 0 && inline is LayoutInline.Text { IsField: false } text && cut < text.Value.Length
                    ? text with { Value = text.Value[cut..], SourceOffset = line.Start, SourceLength = text.SourceLength - cut }
                    : inline);
            }

            yield return paragraph with { Inlines = inlines, Bullet = null, Style = paragraph.Style with { IndentPt = 0, SpaceBefore = default } };
        }
    }
}
