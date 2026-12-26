// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The theme fields of spec 08 section 12.1 (FR-THM-200). Outline: the theme names of the deck, when there is more than one master or
/// the theme is not a default one. Style: per master the colors, the color map and the fonts; per shape its style references. Full: per
/// master the format scheme, the color variants, custom colors and theme family; per page its theme and color map overrides. The
/// effective colors of elements with their slot names are written by <see cref="ValueRendering.ColorOf"/>.
/// </summary>
internal static class DeckViewThemes
{
    // The view reads ThemeForReading: the property Theme makes a theme for a master that has none, which would be a change of the deck.
    private const string OfficeName = "Office Theme";

    // Before All: static fields are set in the order they are written, and the contributors read these.
    private static readonly DeckViewField s_slideTheme = new("themeOverride", DetailLevel.Full);
    private static readonly DeckViewField s_slideMap = new("colorMapOverride", DetailLevel.Full);
    private static readonly DeckViewField s_layoutTheme = new("themeOverride", DetailLevel.Full);
    private static readonly DeckViewField s_layoutMap = new("colorMapOverride", DetailLevel.Full);
    private static readonly DeckViewField s_notesTheme = new("themeOverride", DetailLevel.Full);
    private static readonly DeckViewField s_notesMap = new("colorMapOverride", DetailLevel.Full);

    /// <summary>Gets the contributors.</summary>
    internal static IDeckViewContributor[] All { get; } =
        [new DeckThemes(), new MasterTheme(), new StyleReferences(), new SlideOverrides(), new LayoutOverrides(), new NotesOverrides()];

    private static DeckViewValue Object(params (string Name, DeckViewValue? Value)[] members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(
            [.. members.Where(static member => member.Value is not null).Select(static member => new KeyValuePair<string, DeckViewValue>(member.Name, member.Value!))]));
    }

    private static DeckViewValue Slot(ThemeColorSlot slot)
    {
        return DeckViewValue.FromToken(ColorTokens.GetSchemeToken(SchemeOf(slot)));
    }

    // The slot names of the theme are those of the color literals.
    private static SchemeColor SchemeOf(ThemeColorSlot slot)
    {
        return slot switch
        {
            ThemeColorSlot.Dark1 => SchemeColor.Dark1,
            ThemeColorSlot.Light1 => SchemeColor.Light1,
            ThemeColorSlot.Dark2 => SchemeColor.Dark2,
            ThemeColorSlot.Light2 => SchemeColor.Light2,
            ThemeColorSlot.Accent1 => SchemeColor.Accent1,
            ThemeColorSlot.Accent2 => SchemeColor.Accent2,
            ThemeColorSlot.Accent3 => SchemeColor.Accent3,
            ThemeColorSlot.Accent4 => SchemeColor.Accent4,
            ThemeColorSlot.Accent5 => SchemeColor.Accent5,
            ThemeColorSlot.Accent6 => SchemeColor.Accent6,
            ThemeColorSlot.Hyperlink => SchemeColor.Hyperlink,
            _ => SchemeColor.FollowedHyperlink,
        };
    }

    private static DeckViewValue Colors(ColorScheme scheme, EffectiveTheme theme)
    {
        return Object([.. Enum.GetValues<ThemeColorSlot>().Select(slot => (ColorTokens.GetSchemeToken(SchemeOf(slot)), (DeckViewValue?)StyleContributor.HexOf(scheme[slot], theme)))]);
    }

    private static DeckViewValue Fonts(FontScheme fonts)
    {
        static DeckViewValue Collection(ThemeFontCollection collection)
        {
            static DeckViewValue? Face(string typeface)
            {
                return typeface.Length == 0 ? null : DeckViewValue.FromText(typeface);
            }

            return Object(("latin", Face(collection.Latin.Typeface)), ("eastAsian", Face(collection.EastAsian.Typeface)), ("complexScript", Face(collection.ComplexScript.Typeface)));
        }

        return Object(("major", Collection(fonts.Major)), ("minor", Collection(fonts.Minor)));
    }

    private static DeckViewValue Mapped(ColorMap map)
    {
        return Object(("bg1", Slot(map.Background1)), ("tx1", Slot(map.Text1)), ("bg2", Slot(map.Background2)), ("tx2", Slot(map.Text2)));
    }

    private sealed class DeckThemes : DeckViewContributor<Presentation>
    {
        private static readonly DeckViewField s_themes = new("themes", DetailLevel.Outline, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_themes];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            if (node.Masters.Count == 0 || (node.Masters.Count == 1 && node.Masters[0].ThemeForReading.Name is BuiltInThemes.DefaultName or OfficeName or ""))
            {
                return;
            }

            var themes = new List<DeckViewValue>(node.Masters.Count);
            foreach (SlideMaster master in node.Masters)
            {
                themes.Add(Object(
                    ("master", builder.TryGetRef(master, out ElementRef? reference) ? DeckViewValue.FromRef(reference) : null),
                    ("name", DeckViewValue.FromText(master.ThemeForReading.Name))));
            }

            _ = builder.Set(s_themes, DeckViewValue.FromArray(themes));
        }
    }

    private sealed class MasterTheme : DeckViewContributor<SlideMaster>
    {
        private static readonly DeckViewField s_theme = new("theme", DetailLevel.Style, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_formats = new("formatScheme", DetailLevel.Full);
        private static readonly DeckViewField s_variants = new("extraColorSchemes", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_customColors = new("customColors", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_family = new("themeFamily", DetailLevel.Full, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_theme, s_formats, s_variants, s_customColors, s_family];

        protected override void ContributeCore(SlideMaster node, DeckViewNodeBuilder builder)
        {
            if (builder.Detail < DetailLevel.Style)
            {
                return;
            }

            EffectiveTheme effective = node.GetEffectiveTheme();
            _ = builder.Set(
                s_theme,
                Object(
                    ("name", DeckViewValue.FromText(node.ThemeForReading.Name)),
                    ("colors", Colors(effective.Colors, effective)),
                    ("mapped", Mapped(effective.ColorMap)),
                    ("fonts", Fonts(effective.Fonts))));
            if (builder.Detail < DetailLevel.Full)
            {
                return;
            }

            Theme theme = node.ThemeForReading;
            _ = builder.Set(s_formats, Formats(theme.Formats));
            if (theme.ExtraColorSchemes.Count > 0)
            {
                _ = builder.Set(s_variants, DeckViewValue.FromArray(theme.ExtraColorSchemes.Select(static variant => DeckViewValue.FromText(variant.Name))));
            }

            if (theme.CustomColors.Count > 0)
            {
                _ = builder.Set(s_customColors, DeckViewValue.FromArray(theme.CustomColors.Select(custom => Object(
                    ("name", custom.Name is null ? null : DeckViewValue.FromText(custom.Name)),
                    ("color", ValueRendering.ColorOf(custom.Color, effective))))));
            }

            if (theme.Family is { } family)
            {
                _ = builder.Set(s_family, DeckViewValue.FromText(family.Name));
            }
        }

        // What each of the four lists holds: the kinds of the fills, the widths in points and dashes of the lines, the kinds of the effects.
        private static DeckViewValue Formats(FormatScheme formats)
        {
            static DeckViewValue Line(LineProperties line)
            {
                return Object(
                    ("widthPt", line.Width is { } width ? DeckViewValue.FromNumber(Math.Round(width.ToPoints(), 2, MidpointRounding.ToEven)) : null),
                    ("dash", line.Dash is { } dash ? DeckViewValue.FromToken(dash is PresetDash preset ? Operations.LineRequest.Dashes.FirstOrDefault(pair => pair.Value == preset.Value).Key ?? "custom" : "custom") : null));
            }

            static DeckViewValue Effects(EffectStyle style)
            {
                var kinds = new List<string>();
                if (style.Effects is Formatting.EffectList effects)
                {
                    foreach ((string name, object? effect) in new (string, object?)[]
                    {
                        ("blur", effects.Blur), ("fillOverlay", effects.FillOverlay), ("glow", effects.Glow), ("innerShadow", effects.InnerShadow),
                        ("outerShadow", effects.OuterShadow), ("presetShadow", effects.PresetShadow), ("reflection", effects.Reflection), ("softEdge", effects.SoftEdge),
                    })
                    {
                        if (effect is not null)
                        {
                            kinds.Add(name);
                        }
                    }
                }

                if (style.Scene is not null)
                {
                    kinds.Add("scene3d");
                }

                if (style.Shape3D is not null)
                {
                    kinds.Add("shape3d");
                }

                return DeckViewValue.FromArray(kinds.Select(DeckViewValue.FromToken));
            }

            static DeckViewValue FillKind(Fill fill)
            {
                return DeckViewValue.FromToken(StyleContributor.FillType(fill));
            }

            return Object(
                ("fills", DeckViewValue.FromArray(formats.FillStyles.Select(FillKind))),
                ("lines", DeckViewValue.FromArray(formats.LineStyles.Select(Line))),
                ("effects", DeckViewValue.FromArray(formats.EffectStyles.Select(Effects))),
                ("backgroundFills", DeckViewValue.FromArray(formats.BackgroundFillStyles.Select(FillKind))));
        }
    }

    private sealed class StyleReferences : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_styleRef = new("styleRef", DetailLevel.Style);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_styleRef];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            if (builder.Detail < DetailLevel.Style || ShapeStyleReference.Of(node) is not { } style)
            {
                return;
            }

            _ = builder.Set(
                s_styleRef,
                Object(
                    ("line", DeckViewValue.FromInteger(style.Line.Index)),
                    ("fill", DeckViewValue.FromInteger(style.Fill.Index)),
                    ("effect", DeckViewValue.FromInteger(style.Effect.Index)),
                    ("font", DeckViewValue.FromToken(style.Font.Collection switch
                    {
                        ThemeFontCollectionIndex.Major => "major",
                        ThemeFontCollectionIndex.Minor => "minor",
                        _ => "none",
                    }))));
        }
    }

    private static void Overrides(DeckViewNodeBuilder builder, ThemeOverride? theme, ColorMap? map, DeckViewField themeField, DeckViewField mapField)
    {
        if (builder.Detail < DetailLevel.Full)
        {
            return;
        }

        if (theme is { IsEmpty: false })
        {
            _ = builder.Set(
                themeField,
                Object(
                    ("colors", DeckViewValue.FromBoolean(theme.Colors is not null)),
                    ("fonts", DeckViewValue.FromBoolean(theme.Fonts is not null)),
                    ("formats", DeckViewValue.FromBoolean(theme.Formats is not null))));
        }

        if (map is not null)
        {
            _ = builder.Set(mapField, Mapped(map));
        }
    }

    private sealed class SlideOverrides : DeckViewContributor<Slide>
    {
        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_slideTheme, s_slideMap];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            Overrides(builder, node.ThemeOverride, node.ColorMapOverride, s_slideTheme, s_slideMap);
        }
    }

    private sealed class LayoutOverrides : DeckViewContributor<SlideLayout>
    {
        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_layoutTheme, s_layoutMap];

        protected override void ContributeCore(SlideLayout node, DeckViewNodeBuilder builder)
        {
            Overrides(builder, node.ThemeOverride, node.ColorMapOverride, s_layoutTheme, s_layoutMap);
        }
    }

    private sealed class NotesOverrides : DeckViewContributor<NotesSlide>
    {
        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_notesTheme, s_notesMap];

        protected override void ContributeCore(NotesSlide node, DeckViewNodeBuilder builder)
        {
            Overrides(builder, node.ThemeOverride, node.ColorMapOverride, s_notesTheme, s_notesMap);
        }
    }
}
