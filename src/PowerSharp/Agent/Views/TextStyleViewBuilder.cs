// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The text fields of the Style level and the run fields of the Full level (spec 11 section 12.1, FR-TXT-403, FR-TXT-404), as effective values.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>
/// Style, paragraph: <c>format</c> {<c>alignment</c>, <c>lineSpacing</c>, <c>spaceBefore</c>, <c>spaceAfter</c> as {<c>percent</c>} or {<c>points</c>}, <c>marginLeft</c>,
/// <c>marginRight</c>, <c>indent</c> as lengths in points, <c>rtl</c>}; what is zero or off is left out, except the alignment and the line spacing.
/// </description></item>
/// <item><description>
/// <c>bulletFormat</c> {<c>kind</c>, <c>char</c> or <c>scheme</c> and <c>startAt</c>, <c>font</c>, <c>color</c>, <c>size</c>} when a bullet is shown; what follows the text
/// is left out.
/// </description></item>
/// <item><description>
/// <c>style</c>: the formatting that most characters of the runs and fields have, the first one of several: <c>font</c>, <c>eastAsianFont</c> and <c>complexScriptFont</c> (only
/// when the paragraph has such text), <c>size</c> in points, <c>bold</c>, <c>italic</c>, <c>underline</c> (left out when off), <c>color</c> or <c>fill</c>, <c>highlight</c>,
/// <c>language</c>. <c>runs</c>: the ranges that differ from it, each with only the members that differ; <c>highlight</c> is <c>null</c> where there is none.
/// </description></item>
/// <item><description>
/// Full, paragraph: <c>runFormats</c>, every run and field with <c>ref</c> (runs), <c>range</c> and all of its formatting, also what is off.
/// </description></item>
/// </list>
/// <para>The names and tokens are those of <c>setParagraphFormat</c>, <c>setBullets</c> and the run formats of the text operations, so that an agent can write back what it reads.</para>
/// </remarks>
internal static class TextStyleViewBuilder
{
    /// <summary>Gets the contributor of the Style level.</summary>
    internal static IDeckViewContributor Style { get; } = new ParagraphStyleContributor();

    /// <summary>Gets the contributor of the Full level.</summary>
    internal static IDeckViewContributor Full { get; } = new ParagraphFullContributor();

    /// <summary>Returns the token of an enumeration member, its name in camelCase as the operations read it.</summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    /// <param name="value">The member.</param>
    /// <returns>The token.</returns>
    internal static DeckViewValue TokenOf<T>(T value)
        where T : struct, Enum
    {
        return EnumTokens<T>.Values.GetOrAdd(value, static item => DeckViewValue.FromToken(JsonNamingPolicy.CamelCase.ConvertName(item.ToString())));
    }

    /// <summary>Returns a length as the operations read it, in points: <c>7.2pt</c>.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The token.</returns>
    internal static DeckViewValue PointsOf(Length length)
    {
        return DeckViewValue.FromToken(length.ToPoints().ToString("0.###", CultureInfo.InvariantCulture) + "pt");
    }

    private static DeckViewValue Object(List<KeyValuePair<string, DeckViewValue>> members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static (string Text, EffectiveRunProperties Properties)? PartOf(InlineItem item)
    {
        return item switch
        {
            Run run => (run.Text, run.GetEffective()),
            TextField field => (field.CachedText, field.GetEffective()),
            _ => null,
        };
    }

    // The scripts of a text decide which typefaces matter.
    private static (bool EastAsian, bool ComplexScript) ScriptsOf(string text, EffectiveRunProperties run)
    {
        var slots = new FontSlot[text.Length];
        CoreUnicode.ClassifyFontSlots(text, slots, run.Language, run.AlternateLanguage, run.Symbol is not null);
        return (Array.IndexOf(slots, FontSlot.EastAsian) >= 0, Array.IndexOf(slots, FontSlot.ComplexScript) >= 0);
    }

    private static List<KeyValuePair<string, DeckViewValue>> RunMembers(EffectiveRunProperties run, ColorScope theme, bool eastAsian, bool complexScript)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(11) { new("font", DeckViewValue.FromText(run.Latin.Typeface)) };
        if (eastAsian)
        {
            members.Add(new("eastAsianFont", DeckViewValue.FromText(run.EastAsian.Typeface)));
        }

        if (complexScript)
        {
            members.Add(new("complexScriptFont", DeckViewValue.FromText(run.ComplexScript.Typeface)));
        }

        members.Add(new("size", DeckViewValue.FromNumber(run.Size.ToPoints())));
        members.Add(new("bold", DeckViewValue.FromBoolean(run.Bold)));
        members.Add(new("italic", DeckViewValue.FromBoolean(run.Italic)));
        members.Add(new("underline", TokenOf(run.Underline)));
        members.Add(run.Fill is SolidFill solid
            ? new("color", ValueRendering.ColorOf(solid.Color, theme))
            : new("fill", Object(StyleContributor.FillMembers(run.Fill, theme))));
        members.Add(new("highlight", run.Highlight is { } highlight ? ValueRendering.ColorOf(highlight, theme) : DeckViewValue.Null));
        members.Add(new("language", DeckViewValue.FromText(run.Language)));
        return members;
    }

    // The tokens of the values of an enumeration that were described so far: every paragraph has several, and a value never changes.
    private static class EnumTokens<T>
        where T : struct, Enum
    {
        internal static readonly ConcurrentDictionary<T, DeckViewValue> Values = new();
    }

    private sealed class ParagraphStyleContributor : DeckViewContributor<Paragraph>
    {
        private static readonly DeckViewField s_format = new("format", DetailLevel.Style);
        private static readonly DeckViewField s_bullet = new("bulletFormat", DetailLevel.Style, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_style = new("style", DetailLevel.Style, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_runs = new("runs", DetailLevel.Style, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_format, s_bullet, s_style, s_runs];

        protected override void ContributeCore(Paragraph node, DeckViewNodeBuilder builder)
        {
            if (builder.Detail < DetailLevel.Style || LayoutContributor.PageOf(node) is not { } page)
            {
                return;
            }

            var theme = ColorScope.Of(page.GetEffectiveTheme(), builder);
            _ = builder.Set(s_format, FormatOf(node.GetEffective()));
            EffectiveBullet bullet = node.GetEffectiveBullet();
            if (bullet.IsVisible)
            {
                _ = builder.Set(s_bullet, BulletOf(bullet, node, theme));
            }

            List<StyledRange> ranges = RangesOf(node, theme);
            if (ranges.Count == 0)
            {
                return;
            }

            if (ranges.Count == 1)
            {
                _ = builder.Set(s_style, Object(ranges[0].Members.FindAll(static member => !IsOff(member))));
                return;
            }

            List<KeyValuePair<string, DeckViewValue>> dominant = DominantOf(ranges);
            var dominantKeys = dominant.Select(KeyOf).ToHashSet(StringComparer.Ordinal);
            _ = builder.Set(s_style, Object([.. dominant.Where(static member => !IsOff(member))]));
            var runs = new List<DeckViewValue>();
            foreach (StyledRange range in ranges)
            {
                List<KeyValuePair<string, DeckViewValue>> differing = [.. range.Members.Where(member => !dominantKeys.Contains(KeyOf(member)))];
                if (differing.Count > 0)
                {
                    differing.Insert(0, new("range", ContentContributor.Range(range.Start, range.End)));
                    runs.Add(Object(differing));
                }
            }

            if (runs.Count > 0)
            {
                _ = builder.Set(s_runs, DeckViewValue.FromArray(runs));
            }
        }

        private static bool IsOff(KeyValuePair<string, DeckViewValue> member)
        {
            return member.Value.Kind switch
            {
                DeckViewValueKind.Null => true,
                DeckViewValueKind.Boolean => !member.Value.AsBoolean(),
                DeckViewValueKind.Token => member.Key == "underline" && member.Value.AsString() == "none",
                _ => false,
            };
        }

        // Values have no equality of their own, so formatting is compared by its JSON.
        private static string KeyOf(KeyValuePair<string, DeckViewValue> member)
        {
            return member.Key + ":" + member.Value.ToString();
        }

        private static string KeyOf(List<KeyValuePair<string, DeckViewValue>> members)
        {
            return string.Join(",", members.Select(KeyOf));
        }

        // The runs and fields with their members, neighbours with equal formatting as one range. Breaks and math take agent text and end a range.
        private static List<StyledRange> RangesOf(Paragraph paragraph, ColorScope theme)
        {
            var parts = new List<(int Start, int End, EffectiveRunProperties Properties)>();
            bool eastAsian = false;
            bool complexScript = false;
            int offset = 0;
            foreach (InlineItem item in paragraph.Items)
            {
                int length = item.AgentLength;
                if (length > 0 && PartOf(item) is { } part)
                {
                    (bool hasEastAsian, bool hasComplexScript) = ScriptsOf(part.Text, part.Properties);
                    eastAsian |= hasEastAsian;
                    complexScript |= hasComplexScript;
                    parts.Add((offset, offset + length, part.Properties));
                }

                offset += length;
            }

            var ranges = new List<StyledRange>(parts.Count);
            foreach ((int start, int end, EffectiveRunProperties properties) in parts)
            {
                List<KeyValuePair<string, DeckViewValue>> members = RunMembers(properties, theme, eastAsian, complexScript);

                // One range is compared with nothing.
                string key = parts.Count == 1 ? string.Empty : KeyOf(members);
                if (ranges.Count > 0 && ranges[^1] is var last && last.End == start && last.Key == key)
                {
                    ranges[^1] = last with { End = end };
                }
                else
                {
                    ranges.Add(new StyledRange(start, end, key, members));
                }
            }

            return ranges;
        }

        private static List<KeyValuePair<string, DeckViewValue>> DominantOf(List<StyledRange> ranges)
        {
            var totals = new List<(List<KeyValuePair<string, DeckViewValue>> Members, int Count)>();
            var indexes = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (StyledRange range in ranges)
            {
                if (indexes.TryGetValue(range.Key, out int index))
                {
                    totals[index] = totals[index] with { Count = totals[index].Count + range.End - range.Start };
                }
                else
                {
                    indexes.Add(range.Key, totals.Count);
                    totals.Add((range.Members, range.End - range.Start));
                }
            }

            // MaxBy returns the first of equal counts.
            return totals.MaxBy(static total => total.Count).Members;
        }

        private static DeckViewValue FormatOf(EffectiveParagraphProperties paragraph)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>(8)
            {
                new("alignment", TokenOf(paragraph.Alignment)),
                new("lineSpacing", SpacingOf(paragraph.LineSpacing)),
            };
            AddSpacing(members, "spaceBefore", paragraph.SpaceBefore);
            AddSpacing(members, "spaceAfter", paragraph.SpaceAfter);
            AddLength(members, "marginLeft", paragraph.MarginLeft);
            AddLength(members, "marginRight", paragraph.MarginRight);
            AddLength(members, "indent", paragraph.Indent);
            if (paragraph.RightToLeft)
            {
                members.Add(new("rtl", DeckViewValue.FromBoolean(true)));
            }

            return Object(members);
        }

        private static void AddSpacing(List<KeyValuePair<string, DeckViewValue>> members, string name, TextSpacing spacing)
        {
            if (spacing.Unit == TextSpacingUnit.Percent ? spacing.Percent != Ratio.Zero : spacing.Points != Length.Zero)
            {
                members.Add(new(name, SpacingOf(spacing)));
            }
        }

        private static void AddLength(List<KeyValuePair<string, DeckViewValue>> members, string name, Length length)
        {
            if (length != Length.Zero)
            {
                members.Add(new(name, PointsOf(length)));
            }
        }

        private static DeckViewValue SpacingOf(TextSpacing spacing)
        {
            return DeckViewValue.FromObject(new DeckViewObject(
            [
                spacing.Unit == TextSpacingUnit.Percent
                    ? new("percent", DeckViewValue.FromNumber(spacing.Percent.Percent))
                    : new("points", DeckViewValue.FromNumber(spacing.Points.ToPoints())),
            ]));
        }

        private static DeckViewValue BulletOf(EffectiveBullet bullet, Paragraph paragraph, ColorScope theme)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>(6)
            {
                new("kind", DeckViewValue.FromToken(bullet.Kind switch
                {
                    BulletKind.Character => "character",
                    BulletKind.AutoNumber => "number",
                    BulletKind.Picture => "picture",
                    _ => "unknown",
                })),
            };
            if (bullet.Kind == BulletKind.Character && bullet.Character is { Length: > 0 } character)
            {
                members.Add(new("char", DeckViewValue.FromText(character)));
            }

            if (bullet.Kind == BulletKind.AutoNumber && bullet.Scheme is { } scheme)
            {
                members.Add(new("scheme", TokenOf(scheme)));
                if (bullet.StartAt != 1)
                {
                    members.Add(new("startAt", DeckViewValue.FromInteger(bullet.StartAt)));
                }
            }

            if (!bullet.FontFollowsText && bullet.Font is { Typeface.Length: > 0 } font)
            {
                members.Add(new("font", DeckViewValue.FromText(font.Typeface)));
            }

            if (!bullet.ColorFollowsText && bullet.Color is { } color)
            {
                members.Add(new("color", ValueRendering.ColorOf(color, theme)));
            }

            if (bullet.Size is BulletSize.Percent percent)
            {
                members.Add(new("size", Object([new("percent", DeckViewValue.FromNumber(percent.Value.Percent))])));
            }
            // A size that follows the text is resolved to the size of the first item.
            else if (bullet.Size is BulletSize.Points points && paragraph.Items.Select(PartOf).FirstOrDefault(static part => part is not null)?.Properties.Size != points.Value)
            {
                members.Add(new("size", Object([new("points", DeckViewValue.FromNumber(points.Value.ToPoints()))])));
            }

            return Object(members);
        }

        private readonly record struct StyledRange(int Start, int End, string Key, List<KeyValuePair<string, DeckViewValue>> Members);
    }

    private sealed class ParagraphFullContributor : DeckViewContributor<Paragraph>
    {
        private static readonly DeckViewField s_runFormats = new("runFormats", DetailLevel.Full, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_runFormats];

        protected override void ContributeCore(Paragraph node, DeckViewNodeBuilder builder)
        {
            if (builder.Detail < DetailLevel.Full || LayoutContributor.PageOf(node) is not { } page)
            {
                return;
            }

            var theme = ColorScope.Of(page.GetEffectiveTheme(), builder);
            var runs = new List<DeckViewValue>();
            int offset = 0;
            int index = 0;
            foreach (InlineItem item in node.Items)
            {
                int length = item.AgentLength;
                if (PartOf(item) is { } part)
                {
                    var members = new List<KeyValuePair<string, DeckViewValue>>(20);
                    if (item is Run)
                    {
                        members.Add(new("ref", DeckViewValue.FromRef(builder.Ref.Append(RefStep.Run(index++)))));
                    }

                    members.Add(new("range", ContentContributor.Range(offset, offset + length)));
                    members.AddRange(RunMembers(part.Properties, theme, eastAsian: true, complexScript: true));
                    AddDetails(members, part.Properties, theme);
                    runs.Add(Object(members));
                }

                offset += length;
            }

            if (runs.Count > 0)
            {
                _ = builder.Set(s_runFormats, DeckViewValue.FromArray(runs));
            }
        }

        private static void AddDetails(List<KeyValuePair<string, DeckViewValue>> members, EffectiveRunProperties run, ColorScope theme)
        {
            if (run.Symbol is { } symbol)
            {
                members.Add(new("symbolFont", DeckViewValue.FromText(symbol.Typeface)));
            }

            members.Add(new("strike", TokenOf(run.Strike)));
            members.Add(new("caps", TokenOf(run.Caps)));
            members.Add(new("spacing", DeckViewValue.FromNumber(run.Spacing.ToPoints())));
            members.Add(new("kerning", DeckViewValue.FromNumber(run.KerningMinSize.ToPoints())));
            members.Add(new("baseline", DeckViewValue.FromNumber(run.Baseline.Percent)));
            if (run.Outline is { } outline)
            {
                List<KeyValuePair<string, DeckViewValue>> line = outline.Fill is { } fill ? StyleContributor.FillMembers(fill, theme) : [];
                if (outline.Width is { } width)
                {
                    line.Add(new("width", DeckViewValue.FromNumber(width.ToPoints())));
                }

                if (line.Count > 0)
                {
                    members.Add(new("outline", Object(line)));
                }
            }

            List<DeckViewValue> effects = EffectsOf(run.Effects);
            if (effects.Count > 0)
            {
                members.Add(new("effects", DeckViewValue.FromArray(effects)));
            }
        }

        private static List<DeckViewValue> EffectsOf(EffectProperties? effects)
        {
            if (effects is not EffectList list)
            {
                return effects is null ? [] : [DeckViewValue.FromToken("effectGraph")];
            }

            (string Name, object? Effect)[] all =
            [
                ("blur", list.Blur), ("fillOverlay", list.FillOverlay), ("glow", list.Glow), ("innerShadow", list.InnerShadow),
                ("outerShadow", list.OuterShadow), ("presetShadow", list.PresetShadow), ("reflection", list.Reflection), ("softEdge", list.SoftEdge),
            ];
            return [.. all.Where(static effect => effect.Effect is not null).Select(static effect => DeckViewValue.FromToken(effect.Name))];
        }
    }
}
