// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Lists the pages of a selection for the page layout of a session (FR-SCN-003, FR-SCN-004).</summary>
internal static class PageEnumerator
{
    /// <summary>Lists the pages in the order of the selection.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The selection names a slide that does not exist.</exception>
    internal static IReadOnlyList<PageRef> GetPages(SessionSnapshot snapshot, SessionCaches caches, PageSelection selection, CancellationToken ct)
    {
        PageLayoutOptions layout = snapshot.Options.PageLayout;
        SlideCollection slides = snapshot.Presentation.Slides;
        bool withHidden = snapshot.Options.IncludeHiddenSlides || selection.IncludeHidden;
        var pages = new List<PageRef>();
        var shown = new List<int>();
        foreach (int index in selection.Resolve(slides.Count, nameof(selection)))
        {
            ct.ThrowIfCancellationRequested();
            Slide slide = slides[index];
            if (withHidden || !slide.Hidden)
            {
                shown.Add(index);
                Add(slide, index);
            }
        }

        return layout is HandoutPageLayout handout
            ? HandoutPageBuilder.GetPages(snapshot, caches, handout, shown, ct)
            : pages.AsReadOnly();

        void Add(Slide slide, int index)
        {
            var source = ElementRef.Of(slide);
            if (layout is not NotesPageLayout notes)
            {
                pages.Add(new PageRef(ScenePageKind.Slide, index, source));
                return;
            }

            var first = new PageRef(ScenePageKind.NotesPage, index, source);
            pages.Add(first);
            int parts = notes switch
            {
                { Source: NotesPageSource.SlideWithNotes, Notes: NotesPlacement.BelowFull } => NotesPagination.GetParts(
                    snapshot, caches, slide, PageGeometry.GetSize(snapshot, new PageRef(ScenePageKind.Slide, index, source)), ct).Count,
                { Source: NotesPageSource.NotesMaster, ContinueLongNotes: true } => NotesContinuation.CountPages(
                    new PageBuildRequest(snapshot, caches, first, GeneratedNotesPage.FindSource(slide, snapshot.Presentation)) { Slide = slide }, ct),
                _ => 1,
            };
            for (int part = 1; part < parts; part++)
            {
                pages.Add(first with { SubPage = part });
            }
        }
    }
}
