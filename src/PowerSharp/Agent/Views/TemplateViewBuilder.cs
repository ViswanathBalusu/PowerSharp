// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>Builds the <see cref="TemplateView"/> of a presentation or template (spec 38 section 5.2, FR-AIX-020).</summary>
public static class TemplateViewBuilder
{
    /// <summary>Describes what a presentation offers for generation. It reads the model and does not change it.</summary>
    /// <param name="presentation">The presentation or template.</param>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    public static TemplateView DescribeTemplate(this Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        SlideSize size = presentation.SlideSize;
        var themes = new List<TemplateTheme>(presentation.Masters.Count);
        foreach (SlideMaster master in presentation.Masters)
        {
            themes.Add(ThemeOf(master));
        }

        return new TemplateView
        {
            SlideSize = new TemplateSlideSize(
                size.Width.Emu,
                size.Height.Emu,
                OutlineContributor.PresetToken(size.Preset),
                size.Width.Emu >= size.Height.Emu ? "landscape" : "portrait"),
            Themes = themes,
        };
    }

    private static TemplateTheme ThemeOf(SlideMaster master)
    {
        EffectiveTheme effective = master.GetEffectiveTheme();
        ColorScheme scheme = effective.Colors;
        ThemeColorSlot[] slots = Enum.GetValues<ThemeColorSlot>();
        var colors = new TemplateColor[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            ColorF color = effective.Resolve(scheme[slots[i]]);
            colors[i] = new TemplateColor(slots[i], "#" + Hex(color.R) + Hex(color.G) + Hex(color.B));
        }

        FontScheme fonts = effective.Fonts;
        return new TemplateTheme
        {
            Master = ElementRef.Of(master),
            Name = effective.MasterTheme.Name,
            Colors = colors,
            Major = FontsOf(fonts.Major),
            Minor = FontsOf(fonts.Minor),
        };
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
