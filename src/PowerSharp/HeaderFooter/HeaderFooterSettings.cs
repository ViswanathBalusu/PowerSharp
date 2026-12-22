// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>Which pages <see cref="PresentationHeaderFooter.Apply"/> changes (spec 07 section 6.2 step 4).</summary>
public enum HeaderFooterScope
{
    /// <summary>The slides, with the flags of the slide masters and layouts.</summary>
    Slides = 0,

    /// <summary>The notes slides, with the flags of the notes master.</summary>
    Notes = 1,

    /// <summary>The handout master.</summary>
    Handouts = 2,

    /// <summary>All of the above.</summary>
    All = 3,
}

/// <summary>
/// The header and footer items to set on many pages (spec 07 sections 3.4 and 6.2, FR-DOM-127, FR-DOM-128). A <see langword="null"/> property leaves its item as it is. A text or a date
/// shows its item unless the visibility of the item is <see langword="false"/>, in which case the item is hidden and the content is not used.
/// </summary>
/// <param name="FooterVisible">Whether the footer is shown.</param>
/// <param name="FooterText">The text of the footer.</param>
/// <param name="SlideNumberVisible">Whether the slide number is shown.</param>
/// <param name="DateTimeVisible">Whether the date and time are shown.</param>
/// <param name="DateTime">The content of the date and time.</param>
/// <param name="HeaderVisible">Whether the header is shown; notes and handout pages only.</param>
/// <param name="HeaderText">The text of the header; notes and handout pages only.</param>
/// <param name="ExcludeTitleSlides">Whether slides whose layout type is <see cref="SlideLayoutType.Title"/> are left as they are, and title layouts offer no item.</param>
/// <param name="Scope">The pages of <see cref="PresentationHeaderFooter.Apply"/>; <c>ApplyHeaderFooterToDependents</c> ignores it.</param>
public sealed record HeaderFooterSettings(
    bool? FooterVisible = null,
    string? FooterText = null,
    bool? SlideNumberVisible = null,
    bool? DateTimeVisible = null,
    DateTimeItem? DateTime = null,
    bool? HeaderVisible = null,
    string? HeaderText = null,
    bool ExcludeTitleSlides = false,
    HeaderFooterScope Scope = HeaderFooterScope.Slides);
