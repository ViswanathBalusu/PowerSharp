// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Scene;

/// <summary>What the build of one page gets from its session.</summary>
/// <param name="Snapshot">The captured state, shared by all pages.</param>
/// <param name="Caches">The caches of the session, shared by all pages.</param>
/// <param name="Page">The page to build.</param>
/// <param name="Source">The model page that <see cref="PageRef.Source"/> names; its type fits <see cref="PageRef.Kind"/>.</param>
internal sealed record PageBuildRequest(SessionSnapshot Snapshot, SessionCaches Caches, PageRef Page, SlideBase Source)
{
    /// <summary>
    /// Gets what the text fields of the page show. Content of the layout and master has the values of the page it is drawn on; the number of a
    /// handout page is its own.
    /// </summary>
    internal FieldContext Fields => Page.Kind == ScenePageKind.HandoutPage
        ? FieldContext.For(Source) with { SlideNumber = Page.Index + 1 }
        : FieldContext.For(Source);

    /// <summary>Gets the colors of the page, which every part of its build shares.</summary>
    internal PageColorContext Colors => field ??= new PageColorContext(Source);
}

/// <summary>Builds the scene of a page.</summary>
/// <remarks>
/// One instance serves all pages of a session, on several threads at once, so an implementation keeps the state of a page in locals. The result
/// depends only on the request, never on the order of builds or on what is cached (FR-SCN-472). The session checks the version before and after.
/// </remarks>
internal interface ISceneBuilder
{
    /// <summary>Builds a page.</summary>
    ScenePage Build(PageBuildRequest request, CancellationToken ct);
}
