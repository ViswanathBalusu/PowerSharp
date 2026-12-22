// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>Which typefaces PSL4001 finds, and what <c>applyBrandKit</c> writes instead (spec 40 FR-ENH-103).</summary>
internal static class FontFixer
{
    // The font slots of the text whose effective typeface is not allowed, with the name of the slot in messages.
    internal static List<(FontSlot Slot, string Name, string Typeface)> Disallowed(string text, EffectiveRunProperties run, HashSet<string> allowed)
    {
        var slots = new FontSlot[text.Length];
        CoreUnicode.ClassifyFontSlots(text, slots, run.Language, run.AlternateLanguage, run.Symbol is not null);
        var found = new List<(FontSlot, string, string)>();
        foreach ((FontSlot slot, string name, string typeface) in (ReadOnlySpan<(FontSlot, string, string)>)[
            (FontSlot.Latin, "latin", run.Latin.Typeface),
            (FontSlot.EastAsian, "eastAsian", run.EastAsian.Typeface),
            (FontSlot.ComplexScript, "complexScript", run.ComplexScript.Typeface)])
        {
            if (typeface.Length > 0 && Array.IndexOf(slots, slot) >= 0 && !allowed.Contains(typeface))
            {
                found.Add((slot, name, typeface));
            }
        }

        return found;
    }

    // The theme font of the role (major for headings, minor for body) when the kit allows it, else the first allowed family.
    internal static TextFont Replacement(FontSlot slot, bool heading, EffectiveTheme theme, BrandKit kit, HashSet<string> allowed)
    {
        ThemeFontRef reference = slot switch
        {
            FontSlot.EastAsian => heading ? ThemeFontRef.MajorEastAsian : ThemeFontRef.MinorEastAsian,
            FontSlot.ComplexScript => heading ? ThemeFontRef.MajorComplexScript : ThemeFontRef.MinorComplexScript,
            _ => heading ? ThemeFontRef.MajorLatin : ThemeFontRef.MinorLatin,
        };
        return theme.ResolveTypeface(reference, null) is { Length: > 0 } typeface && allowed.Contains(typeface)
            ? TextFont.FromTheme(reference)
            : new TextFont(kit.AllowedFonts[0]);
    }

    internal static void Set(RunProperties properties, FontSlot slot, TextFont font)
    {
        switch (slot)
        {
            case FontSlot.EastAsian:
                properties.EastAsian = font;
                break;
            case FontSlot.ComplexScript:
                properties.ComplexScript = font;
                break;
            default:
                properties.Latin = font;
                break;
        }
    }
}
