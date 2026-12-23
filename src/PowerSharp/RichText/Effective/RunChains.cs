// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>The chains of the run properties (spec 11 section 6.1.2).</summary>
internal static class RunChains
{
    private static readonly TextPropertyChain<Length> s_size = Value(RunProperty.Size, static run => run.Size, TextDefaults.Size);
    private static readonly TextPropertyChain<bool> s_bold = Flag(RunProperty.Bold, static run => run.Bold, static level => level.Bold);
    private static readonly TextPropertyChain<bool> s_italic = Flag(RunProperty.Italic, static run => run.Italic, static level => level.Italic);
    private static readonly TextPropertyChain<TextUnderline> s_underline = Value(RunProperty.Underline, static run => run.Underline, TextUnderline.None);
    private static readonly TextPropertyChain<TextStrike> s_strike = Value(RunProperty.Strike, static run => run.Strike, TextStrike.None);
    private static readonly TextPropertyChain<TextCaps> s_caps = Value(RunProperty.Caps, static run => run.Caps, TextCaps.None);
    private static readonly TextPropertyChain<Length> s_spacing = Value(RunProperty.Spacing, static run => run.Spacing, Length.Zero);
    private static readonly TextPropertyChain<Length> s_kerning = Value(RunProperty.KerningMinSize, static run => run.KerningMinSize, Length.Zero);
    private static readonly TextPropertyChain<Ratio> s_baseline = Value(RunProperty.Baseline, static run => run.Baseline, Ratio.Zero);
    private static readonly TextPropertyChain<string> s_language = TextChain.Run(
        RunProperty.Language, ResolutionChain.Reference<RunProperties, string>(static run => run.Language), static query => query.Scope.Language);

    private static readonly TextPropertyChain<string?> s_alternateLanguage = Optional(RunProperty.AlternateLanguage, static run => run.AlternateLanguage);
    private static readonly TextPropertyChain<TextFont> s_latin =
        Font(RunProperty.Latin, static run => run.Latin, static level => level.Latin, static level => level.Latin, TextDefaults.Latin);

    private static readonly TextPropertyChain<TextFont> s_eastAsian =
        Font(RunProperty.EastAsian, static run => run.EastAsian, static level => level.EastAsian, static level => level.EastAsian, TextDefaults.EastAsian);

    private static readonly TextPropertyChain<TextFont> s_complexScript =
        Font(RunProperty.ComplexScript, static run => run.ComplexScript, static level => level.ComplexScript, static level => level.ComplexScript, TextDefaults.ComplexScript);

    private static readonly TextPropertyChain<TextFont?> s_symbol = Optional(RunProperty.Symbol, static run => run.Symbol);
    private static readonly TextPropertyChain<Fill> s_fill = TextChain.Run(
        RunProperty.Fill,
        ResolutionChain.Reference<RunProperties, Fill>(static run => run.Fill),
        static _ => TextDefaults.Fill,
        static query => TextChain.FromLevel<Fill>(query.Scope.Table is not null, query.Scope.Table?.Color is { } color ? new SolidFill(color) : null, query.Scope.Table?.Source),
        static query => TextChain.FromLevel(query.Scope.ShapeStyle is not null, query.Scope.ShapeStyle?.Fill, query.Scope.ShapeStyle?.Node));

    private static readonly TextPropertyChain<LineProperties?> s_outline = Optional(RunProperty.Outline, static run => run.Outline);
    private static readonly TextPropertyChain<EffectProperties?> s_effects = Optional(RunProperty.Effects, static run => run.Effects);
    private static readonly TextPropertyChain<ColorSpec?> s_highlight = Optional(RunProperty.Highlight, static run => run.Highlight);
    private static readonly TextPropertyChain<UnderlineLine> s_underlineLine = TextChain.Run(
        RunProperty.UnderlineLine, ResolutionChain.Reference<RunProperties, UnderlineLine>(static run => run.UnderlineLine), static _ => TextDefaults.UnderlineLine);

    private static readonly TextPropertyChain<UnderlineFill> s_underlineFill = TextChain.Run(
        RunProperty.UnderlineFill, ResolutionChain.Reference<RunProperties, UnderlineFill>(static run => run.UnderlineFill), static _ => TextDefaults.UnderlineFill);

    private static readonly TextPropertyChain<Hyperlink?> s_clickHyperlink =
        TextChain.Item(RunProperty.ClickHyperlink, TextChain.Optional<RunProperties, Hyperlink>(static run => run.ClickHyperlink), null);

    private static readonly TextPropertyChain<Hyperlink?> s_hoverHyperlink =
        TextChain.Item(RunProperty.HoverHyperlink, TextChain.Optional<RunProperties, Hyperlink>(static run => run.HoverHyperlink), null);

    private static readonly TextPropertyChain<bool> s_rightToLeft = Value(RunProperty.RightToLeft, static run => run.RightToLeft, false);
    private static readonly TextPropertyChain<bool> s_kumimoji = Value(RunProperty.Kumimoji, static run => run.Kumimoji, false);
    private static readonly TextPropertyChain<bool> s_normalizeHeight = Value(RunProperty.NormalizeHeight, static run => run.NormalizeHeight, false);
    private static readonly TextPropertyChain<bool> s_noProof = Value(RunProperty.NoProof, static run => run.NoProof, false);

    /// <summary>Resolves every run property.</summary>
    internal static EffectiveRunProperties Resolve(TextQuery query)
    {
        // Most paragraphs declare no run properties. Their items then differ only in what they declare themselves, and the rest is that of the level.
        return query.Scope.Stamp is { InBatch: false } && query.ParagraphProperties?.DefaultRunPropertiesOrNull is null
            ? ResolveOver(query, query.Scope.GetInheritedRun(query.Level))
            : ResolveAll(query);
    }

    // The chains again, from their first step, the item itself, to the values that the walk over the other steps gave for the level.
    private static EffectiveRunProperties ResolveOver(TextQuery query, EffectiveRunProperties inherited)
    {
        LevelResult<TextFont?> symbol = s_symbol.OwnStep(query);
        return new EffectiveRunProperties(query)
        {
            Size = s_size.ResolveOver(query, inherited.Size),
            Bold = s_bold.ResolveOver(query, inherited.Bold),
            Italic = s_italic.ResolveOver(query, inherited.Italic),
            Underline = s_underline.ResolveOver(query, inherited.Underline),
            Strike = s_strike.ResolveOver(query, inherited.Strike),
            Caps = s_caps.ResolveOver(query, inherited.Caps),
            Spacing = s_spacing.ResolveOver(query, inherited.Spacing),
            KerningMinSize = s_kerning.ResolveOver(query, inherited.KerningMinSize),
            Baseline = s_baseline.ResolveOver(query, inherited.Baseline),
            Language = s_language.ResolveOver(query, inherited.Language),
            AlternateLanguage = s_alternateLanguage.ResolveOver(query, inherited.AlternateLanguage),
            Latin = ResolveFontOver(s_latin, query, inherited.Latin),
            EastAsian = ResolveFontOver(s_eastAsian, query, inherited.EastAsian),
            ComplexScript = ResolveFontOver(s_complexScript, query, inherited.ComplexScript),
            Symbol = symbol is { IsDeclared: true, Value: { } font } ? TextFontResolver.Resolve(font, SourceLevel.Declared, query.Scope.Theme) : inherited.Symbol,
            Fill = s_fill.ResolveOver(query, inherited.Fill),
            Outline = s_outline.ResolveOver(query, inherited.Outline),
            Effects = s_effects.ResolveOver(query, inherited.Effects),
            Highlight = s_highlight.ResolveOver(query, inherited.Highlight),
            UnderlineLine = s_underlineLine.ResolveOver(query, inherited.UnderlineLine),
            UnderlineFill = s_underlineFill.ResolveOver(query, inherited.UnderlineFill),
            ClickHyperlink = s_clickHyperlink.ResolveOver(query, inherited.ClickHyperlink),
            HoverHyperlink = s_hoverHyperlink.ResolveOver(query, inherited.HoverHyperlink),
            RightToLeft = s_rightToLeft.ResolveOver(query, inherited.RightToLeft),
            Kumimoji = s_kumimoji.ResolveOver(query, inherited.Kumimoji),
            NormalizeHeight = s_normalizeHeight.ResolveOver(query, inherited.NormalizeHeight),
            NoProof = s_noProof.ResolveOver(query, inherited.NoProof),
        };
    }

    /// <summary>Resolves every run property through every step of the chains.</summary>
    internal static EffectiveRunProperties ResolveAll(TextQuery query)
    {
        EffectiveValue<TextFont?> symbol = s_symbol.Resolve(query);
        return new EffectiveRunProperties(query)
        {
            Size = s_size.Resolve(query).Value,
            Bold = s_bold.Resolve(query).Value,
            Italic = s_italic.Resolve(query).Value,
            Underline = s_underline.Resolve(query).Value,
            Strike = s_strike.Resolve(query).Value,
            Caps = s_caps.Resolve(query).Value,
            Spacing = s_spacing.Resolve(query).Value,
            KerningMinSize = s_kerning.Resolve(query).Value,
            Baseline = s_baseline.Resolve(query).Value,
            Language = s_language.Resolve(query).Value,
            AlternateLanguage = s_alternateLanguage.Resolve(query).Value,
            Latin = ResolveFont(s_latin, query),
            EastAsian = ResolveFont(s_eastAsian, query),
            ComplexScript = ResolveFont(s_complexScript, query),
            Symbol = symbol.Value is { } font ? TextFontResolver.Resolve(font, symbol.Source, query.Scope.Theme) : null,
            Fill = s_fill.Resolve(query).Value,
            Outline = s_outline.Resolve(query).Value,
            Effects = s_effects.Resolve(query).Value,
            Highlight = s_highlight.Resolve(query).Value,
            UnderlineLine = s_underlineLine.Resolve(query).Value,
            UnderlineFill = s_underlineFill.Resolve(query).Value,
            ClickHyperlink = s_clickHyperlink.Resolve(query).Value,
            HoverHyperlink = s_hoverHyperlink.Resolve(query).Value,
            RightToLeft = s_rightToLeft.Resolve(query).Value,
            Kumimoji = s_kumimoji.Resolve(query).Value,
            NormalizeHeight = s_normalizeHeight.Resolve(query).Value,
            NoProof = s_noProof.Resolve(query).Value,
        };
    }

    /// <summary>Gets whether neither a run nor anything it inherits from declares a language, so that only the built-in default is left.</summary>
    internal static bool HasDefaultLanguage(Paragraph paragraph, Run run)
    {
        return s_language.Resolve(TextQuery.Of(paragraph, run.Properties)).Source == SourceLevel.BuiltInDefault;
    }

    internal static EffectiveExplanation Explain(RunProperty property, TextQuery query)
    {
        return property switch
        {
            RunProperty.Size => s_size.Explain(query),
            RunProperty.Bold => s_bold.Explain(query),
            RunProperty.Italic => s_italic.Explain(query),
            RunProperty.Underline => s_underline.Explain(query),
            RunProperty.Strike => s_strike.Explain(query),
            RunProperty.Caps => s_caps.Explain(query),
            RunProperty.Spacing => s_spacing.Explain(query),
            RunProperty.KerningMinSize => s_kerning.Explain(query),
            RunProperty.Baseline => s_baseline.Explain(query),
            RunProperty.Language => s_language.Explain(query),
            RunProperty.AlternateLanguage => s_alternateLanguage.Explain(query),
            RunProperty.Latin => s_latin.Explain(query),
            RunProperty.EastAsian => s_eastAsian.Explain(query),
            RunProperty.ComplexScript => s_complexScript.Explain(query),
            RunProperty.Symbol => s_symbol.Explain(query),
            RunProperty.Fill => s_fill.Explain(query),
            RunProperty.Outline => s_outline.Explain(query),
            RunProperty.Effects => s_effects.Explain(query),
            RunProperty.Highlight => s_highlight.Explain(query),
            RunProperty.UnderlineLine => s_underlineLine.Explain(query),
            RunProperty.UnderlineFill => s_underlineFill.Explain(query),
            RunProperty.ClickHyperlink => s_clickHyperlink.Explain(query),
            RunProperty.HoverHyperlink => s_hoverHyperlink.Explain(query),
            RunProperty.RightToLeft => s_rightToLeft.Explain(query),
            RunProperty.Kumimoji => s_kumimoji.Explain(query),
            RunProperty.NormalizeHeight => s_normalizeHeight.Explain(query),
            RunProperty.NoProof => s_noProof.Explain(query),
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "The value is not a member of the enumeration."),
        };
    }

    private static ResolvedTextFont ResolveFont(TextPropertyChain<TextFont> chain, TextQuery query)
    {
        EffectiveValue<TextFont> font = chain.Resolve(query);
        return TextFontResolver.Resolve(font.Value, query.Scope.Chart is null ? font.Source : Charts.ChartTextLevels.NameOf(font.Source), query.Scope.Theme);
    }

    private static ResolvedTextFont ResolveFontOver(TextPropertyChain<TextFont> chain, TextQuery query, ResolvedTextFont inherited)
    {
        LevelResult<TextFont> own = chain.OwnStep(query);
        return own.IsDeclared ? TextFontResolver.Resolve(own.Value, SourceLevel.Declared, query.Scope.Theme) : inherited;
    }

    private static TextPropertyChain<T> Value<T>(RunProperty property, Func<RunProperties, T?> read, T builtInDefault)
        where T : struct
    {
        return TextChain.Run(property, TextChain.Value(read), _ => builtInDefault);
    }

    private static TextPropertyChain<bool> Flag(RunProperty property, Func<RunProperties, bool?> read, Func<TableTextLevel, bool?> table)
    {
        return TextChain.Run(
            property,
            TextChain.Value(read),
            static _ => false,
            query => query.Scope.Table is { } level ? TextChain.FromLevel(true, table(level), level.Source) : LevelResult<bool>.Absent);
    }

    private static TextPropertyChain<T?> Optional<T>(RunProperty property, Func<RunProperties, T?> read)
        where T : class
    {
        return TextChain.Run(property, TextChain.Optional(read), static _ => null);
    }

    private static TextPropertyChain<TextFont> Font(
        RunProperty property,
        Func<RunProperties, TextFont?> read,
        Func<TableTextLevel, TextFont?> table,
        Func<ShapeStyleTextLevel, TextFont?> shapeStyle,
        TextFont builtInDefault)
    {
        return TextChain.Run(
            property,
            ResolutionChain.Reference(read),
            _ => builtInDefault,
            query => query.Scope.Table is { } level ? TextChain.FromLevel(true, table(level), level.Source) : LevelResult<TextFont>.Absent,
            query => query.Scope.ShapeStyle is { } level ? TextChain.FromLevel(true, shapeStyle(level), level.Node) : LevelResult<TextFont>.Absent);
    }
}
