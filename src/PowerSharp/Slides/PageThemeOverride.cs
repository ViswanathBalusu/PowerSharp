// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Themes;

namespace PowerSharp;

/// <summary>
/// The theme a page inherits when its own theme override is left out (spec 08 section 6.1, steps 2 to 4): the theme of its master and,
/// for a slide, the theme override of its layout. Each component comes from the layout's override when that has it and from the master's
/// theme otherwise.
/// </summary>
internal readonly struct InheritedTheme
{
    /// <summary>Initializes the inherited theme.</summary>
    /// <param name="master">The theme of the master, the notes master or the handout master of the page.</param>
    /// <param name="layoutOverride">The theme override of the layout of a slide, or <see langword="null"/>.</param>
    internal InheritedTheme(Theme master, ThemeOverride? layoutOverride)
    {
        ArgumentNullException.ThrowIfNull(master);
        Master = master;
        LayoutOverride = layoutOverride;
    }

    /// <summary>Gets the theme of the master.</summary>
    internal Theme Master { get; }

    /// <summary>Gets the theme override of the layout, or <see langword="null"/>.</summary>
    internal ThemeOverride? LayoutOverride { get; }

    /// <summary>Gets the inherited color scheme.</summary>
    internal ColorScheme Colors => LayoutOverride?.Colors ?? Master.Colors;

    /// <summary>Gets the inherited font scheme.</summary>
    internal FontScheme Fonts => LayoutOverride?.Fonts ?? Master.Fonts;

    /// <summary>Gets the inherited format scheme.</summary>
    internal FormatScheme Formats => LayoutOverride?.Formats ?? Master.Formats;
}

/// <summary>
/// Finds what the page of a <see cref="ThemeOverride"/> inherits (FR-THM-103). The composition of the effective theme of a page
/// (<c>GetEffectiveTheme</c>, T08.02.03) builds on the same lookup.
/// </summary>
internal static class PageThemeOverride
{
    /// <summary>
    /// Returns the theme that the page of <paramref name="target"/> inherits when <paramref name="target"/> is left out.
    /// </summary>
    /// <param name="target">The override, which must be the theme override of a page.</param>
    /// <returns>The inherited theme.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="target"/> is not the theme override of a page, or the page has no master to inherit from.
    /// </exception>
    internal static InheritedTheme FindInherited(ThemeOverride target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Parent is not SlideBase page)
        {
            throw new InvalidOperationException(
                "The theme override is not the theme override of a slide, a layout or a notes slide, so there is no page to inherit a theme from. Assign it to the page first.");
        }

        InheritedTheme? inherited = page switch
        {
            SlideLayout layout when layout.Master is { } master => new InheritedTheme(master.Theme, null),
            NotesSlide notes when notes.HomePresentation.NotesMaster is { } notesMaster => new InheritedTheme(notesMaster.Theme, null),

            // A slide has no layout binding in the model yet (T07.09.01), the same gap as PlaceholderMatcher.FindCounterpart: once it
            // has one, the case is new InheritedTheme(layout.Master.Theme, layout.ThemeOverride).
            _ => null,
        };

        return inherited ?? throw new InvalidOperationException(
            page.DiagnosticName + " has no master or layout to inherit a theme from.");
    }
}
