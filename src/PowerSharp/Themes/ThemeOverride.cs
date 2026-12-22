// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.SmartArt;

namespace PowerSharp.Themes;

/// <summary>
/// The components of a theme that a <see cref="ThemeOverride"/> can replace: the colors, the fonts and the formats (spec 08 section 3.3,
/// FR-THM-102, FR-THM-103). Combine the members to select several.
/// </summary>
[Flags]
public enum ThemeComponents
{
    /// <summary>No component.</summary>
    None = 0,

    /// <summary>The color scheme (<c>a:clrScheme</c>).</summary>
    Colors = 1,

    /// <summary>The font scheme (<c>a:fontScheme</c>).</summary>
    Fonts = 2,

    /// <summary>The format scheme (<c>a:fmtScheme</c>).</summary>
    Formats = 4,

    /// <summary>The colors, the fonts and the formats.</summary>
    All = Colors | Fonts | Formats,
}

/// <summary>
/// A theme override (<c>a:themeOverride</c>, ECMA-376 part 1 section 20.1.6.10, spec 08 sections 3.3 and 6.1, FR-THM-101 to
/// FR-THM-103): up to one color scheme, one font scheme and one format scheme that replace the same components of the theme a page
/// inherits. A slide, a slide layout and a notes slide can carry one (<see cref="Slide.ThemeOverride"/>,
/// <see cref="SlideLayout.ThemeOverride"/>, <see cref="NotesSlide.ThemeOverride"/>).
/// </summary>
/// <remarks>
/// <para>
/// The three components are independent: each is <see langword="null"/> (the page inherits it) or present, and setting one never
/// changes another. A component belongs to the override that holds it, like every owned node of the model: assigning a scheme that
/// another node owns throws <see cref="InvalidOperationException"/>, so copy it first (<c>Clone()</c>). Editing a scheme inside an
/// override records its mutations and has no theme family to reset, because an override is not a theme.
/// </para>
/// <para>
/// An override with all three components <see langword="null"/> is <see cref="IsEmpty"/>; the writer then writes no override part
/// (FR-THM-102). <see cref="InitializeFromInherited"/> starts an edit from the theme the page inherits, and <see cref="Clear"/> ends it.
/// </para>
/// </remarks>
public sealed class ThemeOverride : ModelNode
{
    private ColorScheme? _colors;
    private FontScheme? _fonts;
    private FormatScheme? _formats;

    /// <summary>Initializes an empty override: all three components are <see langword="null"/>.</summary>
    public ThemeOverride()
    {
    }

    /// <summary>
    /// Gets or sets the color scheme that replaces the inherited one (<c>a:themeOverride/a:clrScheme</c>), or <see langword="null"/>
    /// when the page inherits its colors.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scheme is owned by another node.</exception>
    public ColorScheme? Colors
    {
        get => _colors;
        set => _ = SetChild(ref _colors, value);
    }

    /// <summary>
    /// Gets or sets the font scheme that replaces the inherited one (<c>a:themeOverride/a:fontScheme</c>), or <see langword="null"/>
    /// when the page inherits its fonts.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scheme is owned by another node.</exception>
    public FontScheme? Fonts
    {
        get => _fonts;
        set => SetFonts(value);
    }

    /// <summary>
    /// Gets or sets the format scheme that replaces the inherited one (<c>a:themeOverride/a:fmtScheme</c>), or <see langword="null"/>
    /// when the page inherits its formats.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scheme is owned by another node.</exception>
    public FormatScheme? Formats
    {
        get => _formats;
        set
        {
            ThemeRelationshipTargets.AttachNode(ThemeRelationshipTargets.PresentationOf(this), value);
            _ = SetChild(ref _formats, value);
        }
    }

    /// <summary>Gets a value indicating whether all three components are <see langword="null"/>; saving then writes no override part (FR-THM-102).</summary>
    public bool IsEmpty => _colors is null && _fonts is null && _formats is null;

    /// <inheritdoc/>
    internal override string DiagnosticName => "ThemeOverride";

    /// <summary>
    /// Replaces each selected component with a deep copy of the same component of the theme that the page of this override inherits, so
    /// that the override can be edited from there (FR-THM-103). The inherited theme is what the page would use without this override: for a
    /// layout the theme of its master, for a notes slide the theme of the notes master, and for a slide the override of its layout
    /// where that has the component and the theme of its master otherwise (spec 08 section 6.1). Components that are not selected stay
    /// as they are. The copies are independent of the inherited theme. One call is one mutation of the presentation.
    /// </summary>
    /// <param name="components">The components to copy; <see cref="ThemeComponents.None"/> changes nothing.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="components"/> has a bit that is not a member of <see cref="ThemeComponents"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The override is not the theme override of a page, or the page has nothing to inherit from: a slide that is not based on a
    /// layout, or a notes slide in a presentation without a notes master. Nothing changes.
    /// </exception>
    public void InitializeFromInherited(ThemeComponents components)
    {
        if ((components & ~ThemeComponents.All) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(components), components, "The value has bits that are not members of ThemeComponents.");
        }

        if (components == ThemeComponents.None)
        {
            return;
        }

        InheritedTheme inherited = PageThemeOverride.FindInherited(this);
        ColorScheme? colors = (components & ThemeComponents.Colors) != 0 ? inherited.Colors.Clone() : null;
        FontScheme? fonts = (components & ThemeComponents.Fonts) != 0 ? inherited.Fonts.Clone() : null;
        FormatScheme? formats = (components & ThemeComponents.Formats) != 0 ? inherited.Formats.Clone() : null;

        // The format scheme that was copied carries the targets of its relationships; this override uses the images from now on.
        ThemeRelationshipTargets.AttachNode(ThemeRelationshipTargets.PresentationOf(this), formats);
        using var batch = ChangeBatch.Begin(this);
        if (colors is not null)
        {
            _ = SetChild(ref _colors, colors);
        }

        if (fonts is not null)
        {
            SetFonts(fonts);
        }

        if (formats is not null)
        {
            _ = SetChild(ref _formats, formats);
        }
    }

    /// <summary>Removes all three components, so that the page inherits the whole theme again (FR-THM-103). One call is one mutation; an empty override changes nothing.</summary>
    public void Clear()
    {
        if (IsEmpty)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        _ = SetChild(ref _colors, null);
        SetFonts(null);
        _ = SetChild(ref _formats, null);
    }

    private void SetFonts(FontScheme? value)
    {
        FontScheme? old = _fonts;
        _ = SetChild(ref _fonts, value);
        SmartArtThemeFonts.OnReplaced(this, old, value);
    }
}
