// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The handout pages (FR-SCN-003, FR-SCN-320): how many there are and what of the handout master they draw. The page number of a handout
/// page is <see cref="PageRef.Index"/> + 1.
/// </summary>
internal static class HandoutPageBuilder
{
    private static readonly HandoutPageLayout s_default = new();

    /// <summary>Gets how many slides a page of a kind shows.</summary>
    internal static int SlotsPerPage(HandoutKind kind)
    {
        return kind switch
        {
            HandoutKind.One => 1,
            HandoutKind.Two => 2,
            HandoutKind.Three => 3,
            HandoutKind.FourHorizontal or HandoutKind.FourVertical => 4,
            HandoutKind.SixHorizontal or HandoutKind.SixVertical => 6,
            _ => 9,
        };
    }

    /// <summary>Lists the ⌈slides ÷ slots⌉ pages that show slides and, when the layout includes them, the pages with their comments.</summary>
    /// <param name="snapshot">The session.</param>
    /// <param name="caches">The caches of the session.</param>
    /// <param name="layout">The layout of the pages.</param>
    /// <param name="slides">The indexes of the slides, in the order of the pages.</param>
    /// <param name="ct">A token that cancels the layout of the comments.</param>
    internal static IReadOnlyList<PageRef> GetPages(SessionSnapshot snapshot, SessionCaches caches, HandoutPageLayout layout, IReadOnlyList<int> slides, CancellationToken ct)
    {
        ElementRef source = SourceRefOf(snapshot.Presentation.HandoutMaster);
        int slots = SlotsPerPage(layout.Kind);
        bool isDefault = slides.SequenceEqual(DefaultSlides(snapshot));
        int count = (slides.Count + slots - 1) / slots;
        var pages = new List<PageRef>(count);
        for (int i = 0; i < count; i++)
        {
            pages.Add(new PageRef(ScenePageKind.HandoutPage, i, source)
            {
                Slides = isDefault ? null : new HandoutSlides([.. slides.Skip(i * slots).Take(slots)]),
            });
        }

        if (layout.IncludeCommentPages && count > 0)
        {
            var all = new HandoutSlides([.. slides]);
            var request = new PageBuildRequest(snapshot, caches, new PageRef(ScenePageKind.HandoutPage, 0, source), MasterOf(snapshot.Presentation));
            int comments = HandoutCommentPages.GetPages(request, all, ct).Count;
            for (int i = 0; i < comments; i++)
            {
                pages.Add(new PageRef(ScenePageKind.HandoutPage, count + i, source) { Slides = isDefault ? null : all.WithComments(i) });
            }
        }

        return pages.AsReadOnly();
    }

    /// <summary>Gets the slides that a handout page shows, which are none on a page with comments.</summary>
    internal static IReadOnlyList<Slide> FindSlides(SessionSnapshot snapshot, PageRef page)
    {
        SlideCollection slides = snapshot.Presentation.Slides;
        HandoutSlides shown = GetShown(snapshot, page);
        return shown.CommentPage is null ? [.. shown.Indexes.Where(index => index < slides.Count).Select(index => slides[index])] : [];
    }

    /// <summary>Adds what a handout page shows to its request: slides, or the comments of all slides of the handout.</summary>
    /// <exception cref="ArgumentException">There are fewer pages with comments.</exception>
    internal static PageBuildRequest Complete(PageBuildRequest request, CancellationToken ct)
    {
        HandoutSlides shown = GetShown(request.Snapshot, request.Page);
        if (shown.CommentPage is not { } number)
        {
            return request with { Slides = FindSlides(request.Snapshot, request.Page) };
        }

        IReadOnlyList<IReadOnlyList<HandoutCommentBlock>> pages = HandoutCommentPages.GetPages(request, new HandoutSlides(shown.Indexes), ct);
        return number < pages.Count ? request with { HandoutComments = pages[number] } : throw NoPage(request.Page);
    }

    private static HandoutSlides GetShown(SessionSnapshot snapshot, PageRef page)
    {
        if (page.Slides is { } own)
        {
            return own;
        }

        HandoutPageLayout layout = LayoutOf(snapshot.Options);
        int slots = SlotsPerPage(layout.Kind);
        int[] all = [.. DefaultSlides(snapshot)];
        int count = (all.Length + slots - 1) / slots;
        return layout.IncludeCommentPages && page.Index >= count
            ? new HandoutSlides(all).WithComments(page.Index - count)
            : new HandoutSlides([.. all.Skip(page.Index * slots).Take(slots)]);
    }
    /// <summary>Gets the layout of handout pages; a session with another page layout draws them with the default one.</summary>
    internal static HandoutPageLayout LayoutOf(RenderOptions options)
    {
        return options.PageLayout as HandoutPageLayout ?? s_default;
    }

    private static IEnumerable<int> DefaultSlides(SessionSnapshot snapshot)
    {
        SlideCollection slides = snapshot.Presentation.Slides;
        return Enumerable.Range(0, slides.Count).Where(index => snapshot.Options.IncludeHiddenSlides || !slides[index].Hidden);
    }

    /// <summary>Gets the master that a handout page is drawn from.</summary>
    /// <remarks>
    /// A presentation without a handout master gives pages without content: an empty master that is not added to the presentation stands in,
    /// because a session changes nothing.
    /// </remarks>
    internal static HandoutMaster FindSource(Presentation presentation, PageRef page, bool hasCommentPages)
    {
        // No layout has more pages with slides than there are slides; Complete looks for those with comments.
        if ((page.Index >= presentation.Slides.Count && !hasCommentPages) || !SourceRefOf(presentation.HandoutMaster).Equals(page.Source))
        {
            throw NoPage(page);
        }

        return MasterOf(presentation);
    }

    private static HandoutMaster MasterOf(Presentation presentation)
    {
        return presentation.HandoutMaster ?? new HandoutMaster(presentation);
    }

    private static ArgumentException NoPage(PageRef page)
    {
        return new ArgumentException(FormattableString.Invariant($"There is no handout page {page.Index} of '{page.Source}' in the presentation."), nameof(page));
    }

    /// <summary>
    /// Tells whether a placeholder of the handout master is on handout pages: the header, footer, date and page number that <c>p:hf</c>
    /// enables; an absent <c>p:hf</c> enables all (SR-SCN-005, SR-SCN-008).
    /// </summary>
    internal static bool IsPlaceholderDrawn(PlaceholderType type, HeaderFooterFlags? flags)
    {
        return type switch
        {
            PlaceholderType.Header => flags?.Header != false,
            PlaceholderType.Footer => flags?.Footer != false,
            PlaceholderType.DateTime => flags?.DateTime != false,
            PlaceholderType.SlideNumber => flags?.SlideNumber != false,
            _ => false,
        };
    }

    private static ElementRef SourceRefOf(HandoutMaster? master)
    {
        return master is null ? ElementRef.Deck : ElementRef.Of(master);
    }
}

/// <summary>The indexes of the slides of one handout page, or of all slides whose comments pages show; two are equal when they have the same slides in the same order.</summary>
internal sealed class HandoutSlides(IReadOnlyList<int> indexes) : IEquatable<HandoutSlides>
{
    internal IReadOnlyList<int> Indexes { get; } = indexes;

    /// <summary>Gets the number of the page among those with the comments of the slides, or <see langword="null"/> for a page with the slides.</summary>
    internal int? CommentPage { get; private init; }

    internal HandoutSlides WithComments(int page)
    {
        return new HandoutSlides(Indexes) { CommentPage = page };
    }

    public bool Equals(HandoutSlides? other)
    {
        return other is not null && CommentPage == other.CommentPage && Indexes.SequenceEqual(other.Indexes);
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as HandoutSlides);
    }

    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(CommentPage);
        foreach (int index in Indexes)
        {
            hash.Add(index);
        }

        return hash.ToHashCode();
    }
}
