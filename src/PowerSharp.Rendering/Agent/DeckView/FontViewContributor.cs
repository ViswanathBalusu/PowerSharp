// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering;

/// <summary>
/// The font fields of a text body (chapter 12 section 12.1, FR-LYT-450). Style: <c>fontChanges</c>, one entry for each requested font that is not drawn as asked for
/// {<c>font</c>, <c>fontUsed</c>, <c>substituted</c>, <c>synthetic</c>, <c>refs</c>}. Full: <c>textLines</c> {<c>paragraph</c>, <c>lines</c>, <c>ranges</c>},
/// <c>fallbackFonts</c> {<c>script</c>, <c>font</c>, <c>characters</c>} and <c>missingGlyphs</c> {<c>character</c>, <c>count</c>}.
/// </summary>
/// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
internal sealed class FontViewContributor(IFontProvider? fonts) : DeckViewContributor<TextBody>
{
    private static readonly DeckViewField s_changes = new("fontChanges", DetailLevel.Style, DeckViewFieldKind.DocumentText);
    private static readonly DeckViewField s_lines = new("textLines", DetailLevel.Full);
    private static readonly DeckViewField s_fallback = new("fallbackFonts", DetailLevel.Full, DeckViewFieldKind.DocumentText);
    private static readonly DeckViewField s_missing = new("missingGlyphs", DetailLevel.Full);

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_changes, s_lines, s_fallback, s_missing];

    protected override void ContributeCore(TextBody node, DeckViewNodeBuilder builder)
    {
        if (builder.Detail < DetailLevel.Style)
        {
            return;
        }

        IFontProvider provider = SharedFonts.For(node.Presentation, fonts);
        DeckFontUse[] uses = [.. DeckFontUse.Of(node, provider)];
        List<DeckViewValue> changes = GetChanges(uses);
        if (changes.Count > 0)
        {
            _ = builder.Set(s_changes, DeckViewValue.FromArray(changes));
        }

        if (builder.Detail < DetailLevel.Full)
        {
            return;
        }

        if (PlacedText.TryCreate(node, provider, CancellationToken.None) is { } placed)
        {
            _ = builder.Set(s_lines, DeckViewValue.FromArray(placed.Layout.Lines.GroupBy(static line => line.ParagraphIndex).Select(static lines => TextLayoutViewContributor.Object(
                new("paragraph", DeckViewValue.FromInteger(lines.Key)),
                new("lines", DeckViewValue.FromInteger(lines.Count())),
                new("ranges", DeckViewValue.FromArray(lines.Select(static line => DeckViewValue.FromArray(
                    DeckViewValue.FromInteger(line.Start), DeckViewValue.FromInteger(line.Start + line.Length)))))))));
        }

        SetCoverage(uses, builder);
    }

    private static List<DeckViewValue> GetChanges(DeckFontUse[] uses)
    {
        var order = new List<(string Font, string Used, string? Synthetic)>();
        var places = new Dictionary<(string Font, string Used, string? Synthetic), RefList>();
        foreach (DeckFontUse use in uses)
        {
            LayoutItem item = use.Use.Item;

            // A character that the font lacks is drawn with another one, which is not news of the font (Full tells it). Without the font, all of them are.
            if (item.Face is not { } face || (item.Origin != FallbackOrigin.Primary && !item.PrimarySubstitutions.Any(DeckFontViewContributor.IsMissing)))
            {
                continue;
            }

            string font = item.Typeface.Trim();
            string? synthetic = (item.SyntheticBold, item.SyntheticItalic) switch
            {
                (true, true) => "boldItalic",
                (true, false) => "bold",
                (false, true) => "italic",
                _ => null,
            };
            if (synthetic is null && !IsSubstituted(font, face.FamilyName))
            {
                continue;
            }

            (string Font, string Used, string? Synthetic) key = (font, face.FamilyName, synthetic);
            if (!places.TryGetValue(key, out RefList? refs))
            {
                places.Add(key, refs = new RefList());
                order.Add(key);
            }

            refs.Add(use.Ref);
        }

        var result = new List<DeckViewValue>(order.Count);
        foreach ((string Font, string Used, string? Synthetic) key in order)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>(5) { new("font", DeckViewValue.FromText(key.Font)), new("fontUsed", DeckViewValue.FromText(key.Used)) };
            if (IsSubstituted(key.Font, key.Used))
            {
                members.Add(new("substituted", DeckViewValue.FromBoolean(true)));
            }

            if (key.Synthetic is not null)
            {
                members.Add(new("synthetic", DeckViewValue.FromToken(key.Synthetic)));
            }

            members.Add(new("refs", DeckViewValue.FromArray(places[key].Refs.Select(DeckViewValue.FromRef))));
            result.Add(TextLayoutViewContributor.Object([.. members]));
        }

        return result;
    }

    private static bool IsSubstituted(string font, string used)
    {
        return !string.Equals(font, used, StringComparison.OrdinalIgnoreCase);
    }

    private static void SetCoverage(DeckFontUse[] uses, DeckViewNodeBuilder builder)
    {
        var fallback = new SortedDictionary<(UnicodeScript Script, string Font), int>();
        var missing = new SortedDictionary<int, int>();
        foreach (DeckFontUse use in uses)
        {
            if (use.Use.IsMissing)
            {
                HashSet<Rune> lacking = [.. LayoutExplanation.MissingCharacters(use.Use)];
                foreach (Rune rune in use.Use.Text.EnumerateRunes())
                {
                    if (lacking.Contains(rune))
                    {
                        missing[rune.Value] = missing.GetValueOrDefault(rune.Value) + 1;
                    }
                }
            }
            else if (use.Use.Item is { Origin: not FallbackOrigin.Primary, Face: { } face } item)
            {
                int count = 0;
                foreach (Rune _ in use.Use.Text.EnumerateRunes())
                {
                    count++;
                }

                fallback[(item.Script, face.FamilyName)] = fallback.GetValueOrDefault((item.Script, face.FamilyName)) + count;
            }
        }

        if (fallback.Count > 0)
        {
            _ = builder.Set(s_fallback, DeckViewValue.FromArray(fallback.Select(static entry => TextLayoutViewContributor.Object(
                new("script", DeckViewValue.FromToken(NameOf(entry.Key.Script))),
                new("font", DeckViewValue.FromText(entry.Key.Font)),
                new("characters", DeckViewValue.FromInteger(entry.Value))))));
        }

        if (missing.Count > 0)
        {
            _ = builder.Set(s_missing, DeckViewValue.FromArray(missing.Select(static entry => TextLayoutViewContributor.Object(
                new("character", DeckViewValue.FromToken(string.Create(CultureInfo.InvariantCulture, $"U+{entry.Key:X4}"))),
                new("count", DeckViewValue.FromInteger(entry.Value))))));
        }
    }

    internal static string NameOf<T>(T value)
        where T : struct, Enum
    {
        return JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
    }
}

/// <summary>
/// The Style field <c>fonts</c> of the deck (chapter 12 section 12.1): <c>used</c> {<c>font</c>, <c>slots</c>, <c>characters</c>}, <c>embedded</c> {<c>font</c>,
/// <c>styles</c>, <c>scope</c>} and <c>missing</c>, the used fonts that are not there.
/// </summary>
/// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
internal sealed class DeckFontViewContributor(IFontProvider? fonts) : DeckViewContributor<Presentation>
{
    private static readonly DeckViewField s_fonts = new("fonts", DetailLevel.Style, DeckViewFieldKind.DocumentText);

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_fonts];

    protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
    {
        if (builder.Detail < DetailLevel.Style || !builder.Includes(s_fonts))
        {
            return;
        }

        IGrouping<string, UsedFont>[] used = [.. node.FontsForReading.GetUsedFonts().Where(static font => font.CharacterCount > 0).GroupBy(static font => font.Typeface, StringComparer.OrdinalIgnoreCase)];
        var members = new List<KeyValuePair<string, DeckViewValue>>(3)
        {
            new("used", DeckViewValue.FromArray(used.Select(static font => TextLayoutViewContributor.Object(
                new("font", DeckViewValue.FromText(font.Key)),
                new("slots", DeckViewValue.FromArray(font.Select(static use => use.Slot).Distinct().Order().Select(static slot => DeckViewValue.FromToken(FontViewContributor.NameOf(slot))))),
                new("characters", DeckViewValue.FromInteger(font.Sum(static use => (long)use.CharacterCount))))))),
        };
        if (node.FontsForReading.EmbeddedFonts.Count > 0)
        {
            members.Add(new("embedded", DeckViewValue.FromArray(node.FontsForReading.EmbeddedFonts.Select(static font => TextLayoutViewContributor.Object(
                new("font", DeckViewValue.FromText(font.Typeface)),
                new("styles", DeckViewValue.FromArray(GetStyles(font).Select(DeckViewValue.FromToken))),
                new("scope", DeckViewValue.FromToken(font.IsSubset ? "usedCharacters" : "allCharacters")))))));
        }

        string[] missing =
        [
            .. SubstitutionReport.Create(DeckFontUse.Of(node.Slides, SharedFonts.For(node, fonts)))
                .Where(static use => IsMissing(use.Info))
                .Select(static use => use.Info.RequestedTypeface)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.Ordinal),
        ];
        if (missing.Length > 0)
        {
            members.Add(new("missing", DeckViewValue.FromArray(missing.Select(DeckViewValue.FromText))));
        }

        _ = builder.Set(s_fonts, TextLayoutViewContributor.Object([.. members]));
    }

    /// <summary>Tells whether a substitution was made because the family is not there.</summary>
    internal static bool IsMissing(FontSubstitutionInfo info)
    {
        return info.RequestedTypeface.Length > 0
            && info.Reason is SubstitutionReason.Missing or SubstitutionReason.RuleWhenMissing or SubstitutionReason.BuiltIn or SubstitutionReason.Default;
    }

    private static IEnumerable<string> GetStyles(EmbeddedFont font)
    {
        if (font.Regular is not null)
        {
            yield return "regular";
        }

        if (font.Bold is not null)
        {
            yield return "bold";
        }

        if (font.Italic is not null)
        {
            yield return "italic";
        }

        if (font.BoldItalic is not null)
        {
            yield return "boldItalic";
        }
    }
}
