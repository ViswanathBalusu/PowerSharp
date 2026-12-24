// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Primitives.Geometry;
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
    /// Gets the slide that the page is about: the slide itself, or that of a notes page, whose <see cref="Source"/> is the notes slide or, when the slide has none,
    /// the notes master. It is <see langword="null"/> for the other pages.
    /// </summary>
    internal Slide? Slide
    {
        get => field ?? Source as Slide;
        init;
    }

    /// <summary>Gets the size of a page that is as large as its content needs, in points, or <see langword="null"/> for the pages of a fixed size.</summary>
    internal SizeF? OwnSize { get; init; }

    /// <summary>Gets the one shape of <see cref="Source"/> that the page shows, or <see langword="null"/> for a page with all of its content.</summary>
    internal ShapePageContent? Shape { get; init; }

    /// <summary>Gets the part of <see cref="Source"/> that the page shows, or <see langword="null"/> for a whole page.</summary>
    internal PagePart? Part { get; init; }

    /// <summary>Gets what the animated shapes of the slide look like: the state of the session, or that of one frame.</summary>
    internal SlideAnimationState? Animation
    {
        get => field ?? Snapshot.Options.AnimationState;
        init;
    }

    /// <summary>Gets the slides whose zooms led to this one, outermost first, when a zoom draws it live.</summary>
    internal IReadOnlyList<Slide> ZoomPath { get; init; } = [];

    /// <summary>Gets a value indicating whether the page is drawn without its background, as a zoom that shows none draws its target.</summary>
    internal bool OmitBackground { get; init; }

    /// <summary>Gets the pages that links lead to: those of the output, or all that the session lists.</summary>
    internal OutputPages Output
    {
        get => field ?? Caches.GetAllPages(Snapshot);
        init;
    }

    /// <summary>Gets the slides that a handout page shows, in the order of its places.</summary>
    internal IReadOnlyList<Slide> Slides { get; init; } = [];

    /// <summary>Gets the comments that a page after those with the slides of a handout shows, or <see langword="null"/> for the other pages.</summary>
    internal IReadOnlyList<HandoutCommentBlock>? HandoutComments { get; init; }

    /// <summary>
    /// Gets what the text fields of the page show. Content of the layout and master has the values of the page it is drawn on; the number of a
    /// handout page is its own.
    /// </summary>
    internal FieldContext Fields => FieldValueResolver.Resolve(this);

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
