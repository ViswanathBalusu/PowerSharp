// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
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

    /// <summary>Lists the ⌈slides ÷ slots⌉ pages that show slides.</summary>
    /// <param name="snapshot">The session.</param>
    /// <param name="layout">The layout of the pages.</param>
    /// <param name="slides">The indexes of the slides, in the order of the pages.</param>
    internal static IReadOnlyList<PageRef> GetPages(SessionSnapshot snapshot, HandoutPageLayout layout, IReadOnlyList<int> slides)
    {
        ElementRef source = SourceRefOf(snapshot.Presentation.HandoutMaster);
        int slots = SlotsPerPage(layout.Kind);
        bool isDefault = slides.SequenceEqual(DefaultSlides(snapshot));
        var pages = new PageRef[(slides.Count + slots - 1) / slots];
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i] = new PageRef(ScenePageKind.HandoutPage, i, source)
            {
                Slides = isDefault ? null : new HandoutSlides([.. slides.Skip(i * slots).Take(slots)]),
            };
        }

        return Array.AsReadOnly(pages);
    }

    /// <summary>Gets the slides that a handout page shows.</summary>
    internal static IReadOnlyList<Slide> FindSlides(SessionSnapshot snapshot, PageRef page)
    {
        SlideCollection slides = snapshot.Presentation.Slides;
        int slots = SlotsPerPage(LayoutOf(snapshot.Options).Kind);
        IEnumerable<int> indexes = page.Slides is { } own ? own.Indexes : DefaultSlides(snapshot).Skip(page.Index * slots).Take(slots);
        return [.. indexes.Where(index => index < slides.Count).Select(index => slides[index])];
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
    internal static HandoutMaster FindSource(Presentation presentation, PageRef page)
    {
        // No layout has more pages than there are slides.
        if (page.Index >= presentation.Slides.Count || !SourceRefOf(presentation.HandoutMaster).Equals(page.Source))
        {
            throw new ArgumentException(
                FormattableString.Invariant($"There is no handout page {page.Index} of '{page.Source}' in the presentation."), nameof(page));
        }

        return presentation.HandoutMaster ?? new HandoutMaster(presentation);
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

/// <summary>The indexes of the slides of one handout page; two are equal when they have the same slides in the same order.</summary>
internal sealed class HandoutSlides(IReadOnlyList<int> indexes) : IEquatable<HandoutSlides>
{
    internal IReadOnlyList<int> Indexes { get; } = indexes;

    public bool Equals(HandoutSlides? other)
    {
        return other is not null && Indexes.SequenceEqual(other.Indexes);
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as HandoutSlides);
    }

    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (int index in Indexes)
        {
            hash.Add(index);
        }

        return hash.ToHashCode();
    }
}
