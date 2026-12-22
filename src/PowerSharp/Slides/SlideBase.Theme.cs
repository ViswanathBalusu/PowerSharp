// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Themes;

namespace PowerSharp;

public abstract partial class SlideBase
{
    /// <summary>Gets the theme and color map that apply to this page (spec 08 sections 6.1 and 6.2, FR-THM-104).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes.</returns>
    public EffectiveTheme GetEffectiveTheme()
    {
        return EffectiveThemeComposer.Get(this);
    }
}
