// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>The lines of the notes that one page shows.</summary>
/// <param name="FirstLine">The index of the first line.</param>
/// <param name="LineCount">The number of lines; 0 when a slide has no notes.</param>
/// <param name="Top">Where the first line starts in the layout, in points.</param>
/// <param name="Height">The height of the lines in points.</param>
internal readonly record struct NotesPart(int FirstLine, int LineCount, float Top, float Height);

/// <summary>Divides the notes below a slide into pages (FR-SCN-284, FR-SCN-285, spec 24 section 6.12).</summary>
internal static class NotesPagination
{
    /// <summary>The notes on one page are at most this many slide heights high.</summary>
    internal const float MaxSlideHeights = 3f;

    /// <summary>The distance of the notes from the left and the right edge, in slide widths.</summary>
    internal const float SideInset = 0.05f;

    // What rounding may add to the height of lines that fill a page.
    private const float Tolerance = 0.05f;

    /// <summary>Gets the parts of the notes of a slide, one for each page; there is always a first one.</summary>
    internal static IReadOnlyList<NotesPart> GetParts(SessionSnapshot snapshot, SessionCaches caches, Slide slide, SizeF slideSize, CancellationToken ct)
    {
        if (slide.Notes is not { } notes)
        {
            return [default];
        }

        var inputs = new TextLayoutInputBuilder(
            FieldContext.For(notes, snapshot.Options.Time),
            new MathInlineObjectProvider(snapshot.Fonts, snapshot.Reporter));
        var request = new PageBuildRequest(snapshot, caches, new PageRef(ScenePageKind.NotesPage, slide.Index, ElementRef.Of(slide)), notes);
        return Layout(inputs, request, notes, slideSize, NotesPlacement.BelowFull, ct) is { } layout ? Divide(layout.Lines, MaxSlideHeights * slideSize.Height) : [default];
    }

    /// <summary>Lays out the notes of a slide in the width of the notes area, or gets <see langword="null"/> when there are none.</summary>
    internal static TextLayout? Layout(TextLayoutInputBuilder inputs, PageBuildRequest request, NotesSlide notes, SizeF slideSize, NotesPlacement placement, CancellationToken ct)
    {
        if (notes.NotesText is not { } body || !PlaceholderFilter.HasContent(body))
        {
            return null;
        }

        // The area takes the place of the placeholder: only the styles of the text are kept.
        bool isCut = placement == NotesPlacement.BelowTruncated;
        var area = new SizeF(slideSize.Width * (1 - (2 * SideInset)), (isCut ? SlideWithNotesComposer.TruncatedHeight : MaxSlideHeights) * slideSize.Height);
        TextLayoutInput input = inputs.Build(body, area) with
        {
            Box = new TextBoxSettings
            {
                InsetLeftPt = 0,
                InsetTopPt = 0,
                InsetRightPt = 0,
                InsetBottomPt = 0,
                VerticalOverflow = isCut ? LayoutVerticalOverflow.Ellipsis : LayoutVerticalOverflow.Overflow,
            },
        };
        return request.Caches.TextLayouts.GetOrLayout(input, request.Snapshot.Fonts, SessionFonts.LayoutOptions(request.Snapshot.Options), ct);
    }

    /// <summary>Puts as many lines on each page as fit in a height, and at least one.</summary>
    internal static IReadOnlyList<NotesPart> Divide(IReadOnlyList<LayoutLine> lines, float maxHeight)
    {
        if (lines.Count == 0)
        {
            return [default];
        }

        var parts = new List<NotesPart>();
        int first = 0;
        for (int i = 1; i <= lines.Count; i++)
        {
            if (i == lines.Count || lines[i].Bounds.Bottom - lines[first].Bounds.Y > maxHeight + Tolerance)
            {
                parts.Add(new NotesPart(first, i - first, lines[first].Bounds.Y, lines[i - 1].Bounds.Bottom - lines[first].Bounds.Y));
                first = i;
            }
        }

        return parts;
    }
}
