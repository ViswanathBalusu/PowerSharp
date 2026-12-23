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
    private EffectiveTheme? _over;

    internal PageColorContext(SlideBase page)
    {
        _page = page;
    }

    /// <summary>Gets the effective theme of the page, resolved on first use, or that of the chart that is drawn when it has its own.</summary>
    internal EffectiveTheme Theme => _over ?? (_theme ??= _page.GetEffectiveTheme());

    /// <summary>Makes another theme give the colors until the scope is closed: a chart can override the theme and the color map of its page (SR-CHR-010).</summary>
    /// <param name="theme">The theme, or <see langword="null"/> to change nothing.</param>
    internal ThemeScope Use(EffectiveTheme? theme)
    {
        EffectiveTheme? before = _over;
        _over = theme ?? before;
        return new ThemeScope(this, before);
    }

    /// <summary>Resolves a color on this page.</summary>
    internal ColorF Resolve(ColorSpec color)
    {
        return Theme.Resolve(color);
    }

    /// <summary>Gives the colors back to the theme before.</summary>
    internal readonly ref struct ThemeScope(PageColorContext owner, EffectiveTheme? before)
    {
        public void Dispose()
        {
            owner._over = before;
        }
    }
}
