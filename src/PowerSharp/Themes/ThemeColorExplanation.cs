// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Themes;

/// <summary>How <see cref="EffectiveTheme.Explain"/> arrived at a color (FR-THM-107).</summary>
public sealed class ThemeColorExplanation
{
    internal ThemeColorExplanation(
        ColorResolution resolution,
        SchemeColor? name,
        ThemeColorSlot? slot,
        SourceLevel colorMapSource,
        SourceLevel colorsSource,
        ColorSpec? placeholderColor,
        bool isPlaceholderColorMissing)
    {
        Resolution = resolution;
        Name = name;
        Slot = slot;
        ColorMapSource = colorMapSource;
        ColorsSource = colorsSource;
        PlaceholderColor = placeholderColor;
        IsPlaceholderColorMissing = isPlaceholderColorMissing;
    }

    /// <summary>Gets the resolved color and every step of the resolution, with the transforms.</summary>
    public ColorResolution Resolution { get; }

    /// <summary>Gets the scheme color name of the color, or <see langword="null"/> for a color that is not a scheme color.</summary>
    public SchemeColor? Name { get; }

    /// <summary>Gets the slot that the color map and the placeholder color in scope lead to, or <see langword="null"/> when no slot is involved.</summary>
    public ThemeColorSlot? Slot { get; }

    /// <summary>Gets where the color map that was applied comes from.</summary>
    public SourceLevel ColorMapSource { get; }

    /// <summary>Gets where the color scheme that supplied the slot comes from.</summary>
    public SourceLevel ColorsSource { get; }

    /// <summary>Gets the placeholder color in scope.</summary>
    public ColorSpec? PlaceholderColor { get; }

    /// <summary>Gets a value indicating whether the color is <c>phClr</c> and resolved as <c>tx1</c> because no usable color was in scope (PS0809).</summary>
    public bool IsPlaceholderColorMissing { get; }
}
