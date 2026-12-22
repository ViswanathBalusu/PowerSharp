// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;

namespace PowerSharp.Rendering.Scene;

/// <summary>The pages of an output in their order, which links to slides are counted in (FR-SCN-401).</summary>
/// <param name="getPages">Lists the pages when a link needs them.</param>
/// <param name="getSlides">Gets the slides that a handout page shows.</param>
internal sealed class OutputPages(Func<IReadOnlyList<PageRef>> getPages, Func<PageRef, IReadOnlyList<Slide>> getSlides)
{
    private readonly Lazy<Dictionary<ElementRef, int>> _positions = new(() => Find(getPages(), getSlides), LazyThreadSafetyMode.PublicationOnly);

    /// <summary>Makes the pages of an output of a session.</summary>
    internal static OutputPages Of(SessionSnapshot snapshot, IReadOnlyList<PageRef> pages)
    {
        return new OutputPages(() => pages, page => HandoutPageBuilder.FindSlides(snapshot, page));
    }

    /// <summary>Finds the first page that shows a slide: the slide itself, its notes page or the handout page with it.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="page">The position of the page in the output, from 0.</param>
    /// <returns><see langword="false"/> when no page shows the slide.</returns>
    internal bool TryFind(Slide slide, out int page)
    {
        page = 0;
        return ElementRef.TryOf(slide, out ElementRef? reference) && _positions.Value.TryGetValue(reference, out page);
    }

    private static Dictionary<ElementRef, int> Find(IReadOnlyList<PageRef> pages, Func<PageRef, IReadOnlyList<Slide>> getSlides)
    {
        var positions = new Dictionary<ElementRef, int>();
        for (int i = 0; i < pages.Count; i++)
        {
            switch (pages[i].Kind)
            {
                case ScenePageKind.Slide or ScenePageKind.NotesPage:
                    _ = positions.TryAdd(pages[i].Source, i);
                    break;
                case ScenePageKind.HandoutPage:
                    foreach (ElementRef slide in getSlides(pages[i]).Select(static slide => ElementRef.Of(slide)))
                    {
                        _ = positions.TryAdd(slide, i);
                    }

                    break;
                default:
                    break;
            }
        }

        return positions;
    }
}
