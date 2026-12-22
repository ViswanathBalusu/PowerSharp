// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The colors of one page (FR-SCN-050, RR-THM-001): the effective theme and color map of the page that is drawn, which also apply to the
/// content of its layout and master. What draws takes its colors from here and not from the page that declares a shape. One thread uses it.
/// </summary>
internal sealed class PageColorContext
{
    private readonly SlideBase _page;
    private EffectiveTheme? _theme;

    internal PageColorContext(SlideBase page)
    {
        _page = page;
    }

    /// <summary>Gets the effective theme of the page, resolved on first use.</summary>
    internal EffectiveTheme Theme => _theme ??= _page.GetEffectiveTheme();

    /// <summary>Gets the theme of the page with the color that <c>phClr</c> stands for in a style of the theme.</summary>
    internal EffectiveTheme WithStyleColor(ColorSpec? styleColor)
    {
        return styleColor is null ? Theme : Theme.WithPlaceholderColor(styleColor);
    }

    /// <summary>Resolves a color on this page.</summary>
    internal ColorF Resolve(ColorSpec color, ColorSpec? styleColor = null)
    {
        return WithStyleColor(styleColor).Resolve(color);
    }
}
