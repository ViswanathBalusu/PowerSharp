// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Lint;

/// <summary>The rules about the fonts that draw the text of a slide (chapter 12 section 12.4, FR-LYT-456): PSL1201, PSL1202 and PSL1205.</summary>
internal static class FontResolutionRules
{
    internal static ILintRule[] Create(ILayoutMeasurement measurement)
    {
        return [new SubstitutedFontRule(measurement), new MissingCharacterRule(measurement), new SyntheticStyleRule(measurement)];
    }

    /// <summary>Gets the fonts that a slide is measured with.</summary>
    internal static IFontProvider GetFonts(LintContext context, ILayoutMeasurement measurement)
    {
        return measurement is LayoutMeasurement own ? own.GetFonts(context.Presentation) : SharedFonts.For(context.Presentation, null);
    }

    // The text of the slide itself: what its layout and its master show is not the slide's to fix.
    internal static IEnumerable<DeckFontUse> GetUses(LintContext context, IFontProvider fonts)
    {
        var builder = new TextLayoutInputBuilder();
        foreach (TextBody body in DeckFontUse.GetBodies(context.Slide))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            foreach (DeckFontUse use in DeckFontUse.Of(body, fonts, builder))
            {
                yield return use;
            }
        }
    }

    // Everywhere, because the font can come from the master, and in the theme when it is one of its fonts.
    private static ReplaceFontOperation Replace(LintContext context, string from, string to)
    {
        EffectiveTheme theme = context.Slide.GetEffectiveTheme();
        bool isThemeFont = new[] { theme.Fonts.Major, theme.Fonts.Minor }
            .SelectMany(static set => (string[])[set.Latin.Typeface, set.EastAsian.Typeface, set.ComplexScript.Typeface])
            .Any(name => string.Equals(name, from, StringComparison.OrdinalIgnoreCase));
        return new ReplaceFontOperation { From = from, To = to, IncludeTheme = isThemeFont };
    }

    /// <summary>PSL1201: a font that is not there and whose substitute has other widths.</summary>
    private sealed class SubstitutedFontRule(ILayoutMeasurement measurement) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1201", LintRuleTarget.Slide, requiresLayout: true);

        public void Check(LintContext context)
        {
            var order = new List<(string Font, string Used)>();
            var places = new Dictionary<string, RefList>(StringComparer.OrdinalIgnoreCase);
            foreach (DeckFontUse use in GetUses(context, GetFonts(context, measurement)))
            {
                // When no font replaces the family, the characters come from the fallback fonts one by one.
                if (use.Use.Item.Face?.FamilyName is not { } used || use.Use.GetSubstitutions().FirstOrDefault(DeckFontViewContributor.IsMissing) is not { } change)
                {
                    continue;
                }

                string font = change.RequestedTypeface;
                if (string.Equals(font, used, StringComparison.OrdinalIgnoreCase) || BuiltInSubstitutions.IsMetricCompatible(font, used))
                {
                    continue;
                }

                if (!places.TryGetValue(font, out RefList? refs))
                {
                    places.Add(font, refs = new RefList());
                    order.Add((font, used));
                }

                refs.Add(use.Ref);
            }

            foreach ((string font, string used) in order)
            {
                if (places[font].Refs is [var first, ..] refs)
                {
                    context.Report(
                        first,
                        "{font} is drawn as {fontUsed} in {places} places.",
                        [new LintValue("font", font), new LintValue("fontUsed", used), new LintValue("places", refs.Count)],
                        [Replace(context, font, used)]);
                }
            }
        }
    }

    /// <summary>PSL1202: characters that no font has. There is no font to name, so nothing is suggested.</summary>
    private sealed class MissingCharacterRule(ILayoutMeasurement measurement) : ILintRule
    {
        private const int MostNamed = 8;

        public LintRuleDescriptor Descriptor { get; } = new("PSL1202", LintRuleTarget.Slide, requiresLayout: true);

        public void Check(LintContext context)
        {
            var order = new List<ElementRef>();
            var missing = new Dictionary<ElementRef, SortedSet<Rune>>();
            foreach (DeckFontUse use in GetUses(context, GetFonts(context, measurement)))
            {
                if (!use.Use.IsMissing || use.Ref is not { } reference)
                {
                    continue;
                }

                if (!missing.TryGetValue(reference, out SortedSet<Rune>? characters))
                {
                    missing.Add(reference, characters = []);
                    order.Add(reference);
                }

                characters.UnionWith(LayoutExplanation.MissingCharacters(use.Use));
            }

            foreach (ElementRef reference in order)
            {
                SortedSet<Rune> characters = missing[reference];
                if (characters.Count > 0)
                {
                    string names = string.Join(' ', characters.Take(MostNamed).Select(static rune => string.Create(CultureInfo.InvariantCulture, $"U+{rune.Value:X4}")));
                    context.Report(
                        reference,
                        "{count} characters are missing: {characters}.",
                        [new LintValue("count", characters.Count), new LintValue("characters", characters.Count > MostNamed ? names + " ..." : names)]);
                }
            }
        }
    }

    /// <summary>PSL1205: bold or italic that is drawn from a face that is not.</summary>
    private sealed class SyntheticStyleRule(ILayoutMeasurement measurement) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1205", LintRuleTarget.Slide, requiresLayout: true);

        public void Check(LintContext context)
        {
            IFontProvider fonts = GetFonts(context, measurement);
            var order = new List<(string Font, bool Bold, bool Italic)>();
            var places = new Dictionary<(string Font, bool Bold, bool Italic), RefList>();
            foreach (DeckFontUse use in GetUses(context, fonts))
            {
                LayoutItem item = use.Use.Item;
                if ((!item.SyntheticBold && !item.SyntheticItalic) || item.Origin != FallbackOrigin.Primary)
                {
                    continue;
                }

                (string Font, bool Bold, bool Italic) key = (item.Typeface.Trim(), item.SyntheticBold, item.SyntheticItalic);
                if (!places.TryGetValue(key, out RefList? refs))
                {
                    places.Add(key, refs = new RefList());
                    order.Add(key);
                }

                refs.Add(use.Ref);
            }

            foreach ((string Font, bool Bold, bool Italic) key in order)
            {
                if (places[key].Refs is not [var first, ..])
                {
                    continue;
                }

                string style = key.Bold ? key.Italic ? "bold italic" : "bold" : "italic";
                context.Report(
                    first,
                    "{font} has no {style} face; it is synthesized in {places} places.",
                    [new LintValue("font", key.Font), new LintValue("style", style), new LintValue("places", places[key].Refs.Count)],
                    FindFamily(context, fonts, key) is { } family ? [Replace(context, key.Font, family)] : []);
            }
        }

        // A font that the deck uses anyway and that has the style, the most used one first.
        private static string? FindFamily(LintContext context, IFontProvider fonts, (string Font, bool Bold, bool Italic) style)
        {
            return context.Presentation.FontsForReading.GetUsedFonts()
                .Where(font => font is { Slot: FontSlot.Latin, CharacterCount: > 0 } && !string.Equals(font.Typeface, style.Font, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(static font => font.CharacterCount).ThenBy(static font => font.Typeface, StringComparer.Ordinal)
                .Select(static font => font.Typeface)
                .FirstOrDefault(family => fonts.Resolve(new FontRequest(family, style.Bold, style.Italic)) is { Face: { } face, SyntheticBold: false, SyntheticItalic: false }
                    && string.Equals(face.FamilyName, family, StringComparison.OrdinalIgnoreCase));
        }
    }
}
