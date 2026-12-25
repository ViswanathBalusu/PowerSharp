// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>How a color appears in a view: the theme slot when it names one, the color shown as hex, and the alpha in percent when not opaque (FR-FMT-422).</summary>
internal static class ColorSummary
{
    public static DeckViewValue Of(ColorSpec color, EffectiveTheme theme)
    {
        // A placeholder color that no style reference replaced shows as the text color.
        return StyleContributor.ColorOf(PlaceholderColorBinding.Bind(color, ColorSpec.FromScheme(SchemeColor.Text1)), theme);
    }
}
