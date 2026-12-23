// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>A color variant of a theme: what <c>applyColorVariant</c> takes by name or by its index in the list.</summary>
/// <param name="Name">The name of the color scheme of the variant.</param>
/// <param name="Colors">The twelve slot colors, in slot order.</param>
public sealed record TemplateColorVariant(string Name, IReadOnlyList<TemplateColor> Colors);

// The themes part of the TemplateView (FR-THM-204): colors, fonts and color variants of each master.
internal static class TemplateViewThemes
{
    internal static TemplateTheme Of(SlideMaster master)
    {
        EffectiveTheme effective = master.GetEffectiveTheme();
        var variants = new List<TemplateColorVariant>(effective.MasterTheme.ExtraColorSchemes.Count);
        foreach (ExtraColorScheme variant in effective.MasterTheme.ExtraColorSchemes)
        {
            variants.Add(new TemplateColorVariant(variant.Name, ColorsOf(effective, variant.Colors)));
        }

        FontScheme fonts = effective.Fonts;
        return new TemplateTheme
        {
            Master = ElementRef.Of(master),
            Name = effective.MasterTheme.Name,
            Colors = ColorsOf(effective, effective.Colors),
            Major = FontsOf(fonts.Major),
            Minor = FontsOf(fonts.Minor),
            Variants = variants,
        };
    }

    private static TemplateColor[] ColorsOf(EffectiveTheme effective, ColorScheme scheme)
    {
        ThemeColorSlot[] slots = Enum.GetValues<ThemeColorSlot>();
        var colors = new TemplateColor[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            ColorF color = effective.Resolve(scheme[slots[i]]);
            colors[i] = new TemplateColor(slots[i], "#" + Hex(color.R) + Hex(color.G) + Hex(color.B));
        }

        return colors;
    }

    private static TemplateFonts FontsOf(ThemeFontCollection fonts)
    {
        return new TemplateFonts(fonts.Latin.Typeface, fonts.EastAsian.Typeface, fonts.ComplexScript.Typeface);
    }

    private static string Hex(float channel)
    {
        return ((int)Math.Round(Math.Clamp(channel, 0f, 1f) * 255.0, MidpointRounding.AwayFromZero)).ToString("X2", CultureInfo.InvariantCulture);
    }
}
