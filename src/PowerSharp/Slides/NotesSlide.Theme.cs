// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp;

// The theme override of the notes slide (spec 08 section 3.3, FR-THM-101).
public sealed partial class NotesSlide
{
    private ThemeOverride? _themeOverride;

    /// <summary>
    /// Gets or sets the theme override of the notes slide (FR-THM-101): the colors, fonts and formats that replace the ones it inherits, each
    /// present or <see langword="null"/> independently (FR-THM-102). <see langword="null"/>, the default, means that it has no override
    /// and inherits the whole theme; an override that is empty (<see cref="ThemeOverride.IsEmpty"/>) is not written to a file.
    /// </summary>
    /// <remarks>
    /// The override belongs to the notes slide until it is replaced. Assigning an override that another node owns throws; assign a new one instead.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The override is owned by another node.</exception>
    public ThemeOverride? ThemeOverride
    {
        get => _themeOverride;
        set
        {
            // The images of the override are taken into this presentation first, so that a failure leaves the page as it was.
            ThemeRelationshipTargets.AttachOverride(HomePresentation, value);
            FontScheme? old = _themeOverride?.Fonts;
            _ = SetChild(ref _themeOverride, value);
            SmartArtThemeFonts.OnReplaced(this, old, value?.Fonts);
        }
    }
}
