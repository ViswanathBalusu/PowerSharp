// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The handout pages (FR-SCN-003, FR-SCN-320): how many there are and what of the handout master they draw. The page number of a handout
/// page is <see cref="PageRef.Index"/> + 1.
/// </summary>
internal static class HandoutPageBuilder
{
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

    /// <summary>Lists the ⌈slides ÷ slots⌉ pages that show a number of slides.</summary>
    internal static IReadOnlyList<PageRef> GetPages(Presentation presentation, HandoutPageLayout layout, int slideCount)
    {
        ElementRef source = SourceRefOf(presentation.HandoutMaster);
        int slots = SlotsPerPage(layout.Kind);
        var pages = new PageRef[(slideCount + slots - 1) / slots];
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i] = new PageRef(ScenePageKind.HandoutPage, i, source);
        }

        return Array.AsReadOnly(pages);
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
