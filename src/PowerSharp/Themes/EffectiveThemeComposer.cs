// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Themes;

/// <summary>
/// Composes the effective theme of a page (spec 08 sections 6.1 and 6.2) and caches it per presentation version (FR-THM-104).
/// </summary>
/// <remarks>
/// A page that lacks its master (a slide without a layout, a layout without a master, a notes slide of a presentation without a
/// notes master) gets the theme and the map of a new master.
/// </remarks>
internal static class EffectiveThemeComposer
{
    private static readonly EffectiveGroup<SlideBase, EffectiveTheme> s_effective = new("EffectiveTheme", Compose);

    public static EffectiveTheme Get(SlideBase page)
    {
        return s_effective.Get(page);
    }

    /// <summary>Gets the theme of the page of a chart with the theme override and the color map override of the chart (FR-CHM-005).</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The theme, or <see langword="null"/> for a chart that is on no page.</returns>
    public static EffectiveTheme? Compose(Charts.Chart chart)
    {
        if (chart.FindAncestor<SlideBase>() is not { } page)
        {
            return null;
        }

        EffectiveTheme theme = Get(page);
        ThemeOverride? own = chart.ThemeOverride;
        ColorMap? map = chart.ColorMapOverride;
        return own is null && map is null ? theme : new EffectiveTheme(
            page,
            theme.MasterTheme,
            own?.Colors is { } colors ? (colors.Clone(), SourceLevel.Declared) : (theme.Colors, theme.ColorsSource),
            own?.Fonts is { } fonts ? (fonts.Clone(), SourceLevel.Declared) : (theme.Fonts, theme.FontsSource),
            own?.Formats is { } formats ? (formats.Clone(), SourceLevel.Declared) : (theme.Formats, theme.FormatsSource),
            map is not null ? (map.Clone(), SourceLevel.Declared) : (theme.ColorMap, theme.ColorMapSource));
    }

    private static EffectiveTheme Compose(SlideBase page)
    {
        ThemeOverride? own = null;
        ThemeOverride? layout = null;
        ColorMap? ownMap = null;
        ColorMap? layoutMap = null;
        Theme? masterTheme = null;
        ColorMap? masterMap = null;
        SlideMaster? slideMaster = null;
        switch (page)
        {
            case Slide slide:
                own = slide.ThemeOverride;
                ownMap = slide.ColorMapOverride;
                layout = slide.Layout?.ThemeOverride;
                layoutMap = slide.Layout?.ColorMapOverride;
                slideMaster = slide.Layout?.Master;
                break;
            case SlideLayout slideLayout:
                layout = slideLayout.ThemeOverride;
                layoutMap = slideLayout.ColorMapOverride;
                slideMaster = slideLayout.Master;
                break;
            case SlideMaster master:
                slideMaster = master;
                break;
            case NotesSlide notes:
                own = notes.ThemeOverride;
                ownMap = notes.ColorMapOverride;
                masterTheme = notes.HomePresentation.NotesMaster?.ThemeOrNull;
                masterMap = notes.HomePresentation.NotesMaster?.ColorMapOrNull;
                break;
            case NotesMaster notesMaster:
                masterTheme = notesMaster.ThemeOrNull;
                masterMap = notesMaster.ColorMapOrNull;
                break;
            case HandoutMaster handout:
                masterTheme = handout.ThemeOrNull;
                masterMap = handout.ColorMapOrNull;
                break;
            default:
                break;
        }

        masterTheme ??= slideMaster?.ThemeOrNull;
        masterMap ??= slideMaster?.ColorMapOrNull;

        // Copies, so that the snapshot does not change with the model.
        Theme theme = masterTheme?.Clone() ?? new Theme();

        (ColorScheme, SourceLevel) colors = own?.Colors is { } ownColors ? (ownColors.Clone(), SourceLevel.Declared)
            : layout?.Colors is { } layoutColors ? (layoutColors.Clone(), SourceLevel.Layout)
            : (theme.Colors, SourceLevel.Master);
        (FontScheme, SourceLevel) fonts = own?.Fonts is { } ownFonts ? (ownFonts.Clone(), SourceLevel.Declared)
            : layout?.Fonts is { } layoutFonts ? (layoutFonts.Clone(), SourceLevel.Layout)
            : (theme.Fonts, SourceLevel.Master);
        (FormatScheme, SourceLevel) formats = own?.Formats is { } ownFormats ? (ownFormats.Clone(), SourceLevel.Declared)
            : layout?.Formats is { } layoutFormats ? (layoutFormats.Clone(), SourceLevel.Layout)
            : (theme.Formats, SourceLevel.Master);
        (ColorMap, SourceLevel) map = ownMap is not null ? (ownMap.Clone(), SourceLevel.Declared)
            : layoutMap is not null ? (layoutMap.Clone(), SourceLevel.Layout)
            : (masterMap?.Clone() ?? new ColorMap(), SourceLevel.Master);

        return new EffectiveTheme(page, theme, colors, fonts, formats, map);
    }
}
