// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>The presentation-wide text style that a text body takes its levels from.</summary>
internal enum TextStyleSelection
{
    /// <summary><c>p:presentation/p:defaultTextStyle</c>.</summary>
    PresentationDefault = 0,

    /// <summary><c>p:txStyles/p:titleStyle</c>.</summary>
    Title,

    /// <summary><c>p:txStyles/p:bodyStyle</c>.</summary>
    Body,

    /// <summary><c>p:txStyles/p:otherStyle</c>.</summary>
    Other,

    /// <summary><c>p:notesMaster/p:notesStyle</c>.</summary>
    Notes,
}

/// <summary>
/// Selects the presentation-wide text style of a text body (spec 11 section 6.1.6, FR-TXT-134). Exactly one applies, as measured with PowerPoint 2019: a title or content placeholder uses
/// the style of its master and never the default text style of the presentation; a date, footer, slide number or header placeholder and a shape that is not a placeholder use the default text
/// style and never <c>p:otherStyle</c>, which serves table cells only.
/// </summary>
internal static class MasterStyleSelector
{
    /// <summary>Selects the style.</summary>
    /// <param name="page">The kind of the page that holds the text.</param>
    /// <param name="placeholder">The type of the placeholder that holds the text, or <see langword="null"/> when the text is not in a placeholder.</param>
    /// <param name="isTableCell">Whether the text is in a table cell, whatever holds the table.</param>
    internal static TextStyleSelection Select(PageKind page, PlaceholderType? placeholder, bool isTableCell)
    {
        if (page == PageKind.HandoutMaster)
        {
            return TextStyleSelection.PresentationDefault;
        }

        bool isNotes = page is PageKind.NotesSlide or PageKind.NotesMaster;
        if (isTableCell)
        {
            return isNotes ? TextStyleSelection.PresentationDefault : TextStyleSelection.Other;
        }

        if (placeholder is not { } type)
        {
            return TextStyleSelection.PresentationDefault;
        }

        return PlaceholderChain.GetTextStyleClass(type) switch
        {
            TextStyleClass.Title => isNotes ? TextStyleSelection.Notes : TextStyleSelection.Title,
            TextStyleClass.Body => isNotes ? TextStyleSelection.Notes : TextStyleSelection.Body,
            _ => TextStyleSelection.PresentationDefault,
        };
    }

    /// <summary>Gets the selected style on a page, or <see langword="null"/> when the page has no master or the master has no such style.</summary>
    internal static ListStyle? GetStyle(SlideBase page, TextStyleSelection selection)
    {
        if (page.HomePresentation.TextStyles is not { } styles)
        {
            return null;
        }

        if (selection == TextStyleSelection.PresentationDefault)
        {
            return styles.GetDefaultTextStyle(page.HomePresentation);
        }

        if (selection == TextStyleSelection.Notes)
        {
            return page.HomePresentation.NotesMaster is { } notes ? styles.GetNotesTextStyle(notes) : null;
        }

        SlideMaster? master = page switch
        {
            Slide slide => slide.Layout?.Master,
            SlideLayout layout => layout.Master,
            _ => page as SlideMaster,
        };
        MasterTextStyles? masterStyles = master is null ? null : styles.GetMasterTextStyles(master);
        return selection switch
        {
            TextStyleSelection.Title => masterStyles?.Title,
            TextStyleSelection.Body => masterStyles?.Body,
            _ => masterStyles?.Other,
        };
    }
}
