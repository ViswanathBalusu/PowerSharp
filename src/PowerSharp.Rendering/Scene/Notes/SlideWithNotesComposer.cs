// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws a slide in its full size with its notes as text below it (FR-SCN-284, FR-SCN-285, spec 24 section 6.12).</summary>
/// <remarks>Further pages have the notes alone.</remarks>
internal static class SlideWithNotesComposer
{
    // In heights of the slide.
    private const float Gap = 0.03f;
    private const float Margins = 0.05f;
    private const float MinHeight = 1.5f;

    /// <summary>The height of cut notes, in heights of the slide.</summary>
    internal const float TruncatedHeight = 0.5f;

    /// <summary>Gets the layout of a page that is drawn here, or <see langword="null"/> for the others.</summary>
    internal static NotesPageLayout? Find(PageBuildRequest request)
    {
        return request.Page.Kind == ScenePageKind.NotesPage && request.Snapshot.Options.PageLayout is NotesPageLayout { Source: NotesPageSource.SlideWithNotes } layout ? layout : null;
    }

    /// <summary>Gets the size of a page in points, or <see langword="null"/> when the slide has no such page.</summary>
    internal static SizeF? GetSize(PageBuildRequest request, Slide slide, NotesPlacement placement, CancellationToken ct)
    {
        SizeF size = GetSlideSize(request, slide);
        int index = request.Page.SubPage;
        if (placement != NotesPlacement.BelowFull)
        {
            return index > 0 ? null : placement == NotesPlacement.None ? size : new SizeF(size.Width, size.Height * (1 + TruncatedHeight + Margins));
        }

        IReadOnlyList<NotesPart> parts = NotesPagination.GetParts(request.Snapshot, request.Caches, slide, size, ct);
        if (index >= parts.Count)
        {
            return null;
        }

        float height = parts[index].Height + ((index == 0 ? 1 + Margins : Margins) * size.Height);
        return new SizeF(size.Width, Math.Max(MinHeight * size.Height, height));
    }

    internal static void Compose(PageBuildState page, Slide slide, NotesPlacement placement)
    {
        SizeF size = GetSlideSize(page.Request, slide);
        int index = page.Request.Page.SubPage;
        if (index == 0)
        {
            var place = new RectangleF(0, 0, size.Width, size.Height);
            using EmissionScope scope = PageStructureTagger.OpenSlide(page, slide, place);
            page.SlideImageTransform = SlideImageEmitter.Draw(page, slide, place);
        }

        if (placement == NotesPlacement.None
            || page.Request.Source is not NotesSlide notes
            || NotesBodyEmitter.FindShape(notes) is not { } shape
            || NotesPagination.Layout(page.TextInputs, page.Request, notes, size, placement, page.CancellationToken) is not { } layout)
        {
            return;
        }

        NotesPart part = placement == NotesPlacement.BelowTruncated
            ? new NotesPart(0, layout.Lines.Count, 0, TruncatedHeight * size.Height)
            : NotesPagination.Divide(layout.Lines, NotesPagination.MaxSlideHeights * size.Height)[index];
        float left = NotesPagination.SideInset * size.Width;
        float top = ((index == 0 ? 1 : 0) + Gap) * size.Height;
        NotesBodyEmitter.EmitPart(page, shape, new RectangleF(left, top, size.Width - (2 * left), Math.Max(1, part.Height)), layout, part, -part.Top, fill: null);
    }

    private static SizeF GetSlideSize(PageBuildRequest request, Slide slide)
    {
        return PageGeometry.GetSize(request.Snapshot, new PageRef(ScenePageKind.Slide, slide.Index, ElementRef.Of(slide)));
    }
}
