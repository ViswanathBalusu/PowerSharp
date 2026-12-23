// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Where the exporters of documents get their pages from (FR-SCN-493): one session for each export, the slides of its selection and the pages in order.
/// </summary>
internal sealed class ExportPageSource : IDisposable
{
    private readonly Presentation _presentation;

    /// <summary>Creates the session of an export.</summary>
    /// <param name="presentation">The presentation. It must not change during the export.</param>
    /// <param name="rendering">How the pages are built.</param>
    /// <param name="layout">What the pages show; it takes the place of <see cref="RenderOptions.PageLayout"/>.</param>
    internal ExportPageSource(Presentation presentation, RenderOptions rendering, PageLayoutOptions layout)
    {
        _presentation = presentation;
        Session = RenderSession.Create(presentation, rendering with { PageLayout = layout }, fonts: null, caches: CacheSwitch.Export);
    }

    internal RenderSession Session { get; }

    public void Dispose()
    {
        Session.Dispose();
    }

    /// <summary>Lists the pages of a selection; it is empty when the selection has no slide.</summary>
    /// <param name="selection">The slides, by their positions from 1.</param>
    internal IReadOnlyList<PageRef> GetPages(ExportPageSelection selection)
    {
        bool withHidden = Session.Options.IncludeHiddenSlides;
        IReadOnlyList<int> positions = (withHidden ? selection with { IncludeHidden = true } : selection).Resolve(_presentation);
        if (positions.Count == 0)
        {
            return [];
        }

        int[] indexes = new int[positions.Count];
        for (int i = 0; i < indexes.Length; i++)
        {
            indexes[i] = positions[i] - 1;
        }

        return Session.GetPages(PageSelection.Slides(indexes) with { IncludeHidden = true });
    }

    /// <summary>Builds pages in the order of the list, up to a number of them ahead on other threads.</summary>
    internal IEnumerable<ScenePage> Build(IReadOnlyList<PageRef> pages, int maxDegreeOfParallelism, CancellationToken ct)
    {
        return Session.BuildPages(pages, maxDegreeOfParallelism, ct);
    }
}
