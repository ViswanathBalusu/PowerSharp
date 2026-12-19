// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>The rules of spec 07 section 6.2 that decide which header and footer items a page offers; the visibility and text operations of later tasks use them.</summary>
internal static class HeaderFooterRules
{
    private static readonly HeaderFooterFlags s_allOff = new(SlideNumber: false, Header: false, Footer: false, DateTime: false);

    /// <summary>
    /// Returns the effective flags of a layout (spec 07 section 6.2 step 1, FR-DOM-120): the layout's own flags, otherwise those of its
    /// master. When neither declares a <c>p:hf</c> element, or the layout is in no master, no item is offered, so every flag of the result is
    /// <see langword="false"/>.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The flags that decide which items <c>Slides.Add</c> copies onto a new slide; never <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    internal static HeaderFooterFlags GetEffectiveFlags(SlideLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return layout.HeaderFooter ?? layout.Master?.HeaderFooter ?? s_allOff;
    }
}
