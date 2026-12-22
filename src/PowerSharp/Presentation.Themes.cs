// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Themes;

namespace PowerSharp;

// Applying themes (spec 08 section 4.9).
public sealed partial class Presentation
{
    /// <summary>
    /// Replaces the theme of the given masters with copies of <paramref name="theme"/> (FR-THM-162, spec 08 section 6.6). Layouts, shapes, color
    /// maps and declared colors stay; scheme references resolve against the new theme. It is one change of the presentation.
    /// </summary>
    /// <param name="theme">The theme. It stays the caller's.</param>
    /// <param name="masters">The masters, or <see langword="null"/> for every slide master. The notes and handout masters change only when listed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="theme"/> or a master is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A page is not a master of this presentation, or the variant does not exist. Nothing changes.</exception>
    public void ApplyTheme(Theme theme, IEnumerable<SlideBase>? masters = null, ApplyThemeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        ThemeApplier.Apply(this, theme, masters, options ?? new ApplyThemeOptions());
    }
}
