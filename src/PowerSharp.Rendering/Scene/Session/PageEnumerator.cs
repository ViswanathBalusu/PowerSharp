// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Rendering.Scene;

/// <summary>Lists the pages of a selection for the page layout of a session (FR-SCN-003, FR-SCN-004).</summary>
internal static class PageEnumerator
{
    /// <summary>Lists the pages in the order of the selection.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The selection names a slide that does not exist.</exception>
    /// <exception cref="NotSupportedException">The page layout has no pages yet.</exception>
    internal static IReadOnlyList<PageRef> GetPages(SessionSnapshot snapshot, PageSelection selection)
    {
        PageLayoutOptions layout = snapshot.Options.PageLayout;
        if (layout is NotesPageLayout)
        {
            // T24.09.01 adds notes pages.
            throw new NotSupportedException("Notes pages cannot be listed yet.");
        }

        SlideCollection slides = snapshot.Presentation.Slides;
        bool withHidden = snapshot.Options.IncludeHiddenSlides || selection.IncludeHidden;
        var pages = new List<PageRef>();
        foreach (int index in selection.Resolve(slides.Count, nameof(selection)))
        {
            Slide slide = slides[index];
            if (withHidden || !slide.Hidden)
            {
                pages.Add(new PageRef(ScenePageKind.Slide, index, ElementRef.Of(slide)));
            }
        }

        return layout is HandoutPageLayout handout
            ? HandoutPageBuilder.GetPages(snapshot.Presentation, handout, pages.Count)
            : pages.AsReadOnly();
    }
}
