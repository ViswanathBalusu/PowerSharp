// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>The chains of the run properties (spec 11 section 6.1.2).</summary>
internal static class RunChains
{
    // Made at the first use: the chains of all properties are more than a type initializer may allocate (NFR-NFR-134).
    private static readonly Lazy<Chains> s_chains = new(static () => new Chains());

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
        Chains chains = s_chains.Value;
        LevelResult<TextFont?> symbol = chains.Symbol.OwnStep(query);
        return new EffectiveRunProperties(query)
        {
            Size = chains.Size.ResolveOver(query, inherited.Size),
            Bold = chains.Bold.ResolveOver(query, inherited.Bold),
            Italic = chains.Italic.ResolveOver(query, inherited.Italic),
            Underline = chains.Underline.ResolveOver(query, inherited.Underline),
            Strike = chains.Strike.ResolveOver(query, inherited.Strike),
            Caps = chains.Caps.ResolveOver(query, inherited.Caps),
            Spacing = chains.Spacing.ResolveOver(query, inherited.Spacing),
            KerningMinSize = chains.Kerning.ResolveOver(query, inherited.KerningMinSize),
            Baseline = chains.Baseline.ResolveOver(query, inherited.Baseline),
            Language = chains.Language.ResolveOver(query, inherited.Language),
            AlternateLanguage = chains.AlternateLanguage.ResolveOver(query, inherited.AlternateLanguage),
            Latin = ResolveFontOver(chains.Latin, query, inherited.Latin),
            EastAsian = ResolveFontOver(chains.EastAsian, query, inherited.EastAsian),
            ComplexScript = ResolveFontOver(chains.ComplexScript, query, inherited.ComplexScript),
            Symbol = symbol is { IsDeclared: true, Value: { } font } ? TextFontResolver.Resolve(font, SourceLevel.Declared, query.Scope.Theme) : inherited.Symbol,
            Fill = chains.Fill.ResolveOver(query, inherited.Fill),
            Outline = chains.Outline.ResolveOver(query, inherited.Outline),
            Effects = chains.Effects.ResolveOver(query, inherited.Effects),
            Highlight = chains.Highlight.ResolveOver(query, inherited.Highlight),
            UnderlineLine = chains.UnderlineLine.ResolveOver(query, inherited.UnderlineLine),
            UnderlineFill = chains.UnderlineFill.ResolveOver(query, inherited.UnderlineFill),
            ClickHyperlink = chains.ClickHyperlink.ResolveOver(query, inherited.ClickHyperlink),
            HoverHyperlink = chains.HoverHyperlink.ResolveOver(query, inherited.HoverHyperlink),
            RightToLeft = chains.RightToLeft.ResolveOver(query, inherited.RightToLeft),
            Kumimoji = chains.Kumimoji.ResolveOver(query, inherited.Kumimoji),
            NormalizeHeight = chains.NormalizeHeight.ResolveOver(query, inherited.NormalizeHeight),
            NoProof = chains.NoProof.ResolveOver(query, inherited.NoProof),
        };
    }

    /// <summary>Resolves every run property through every step of the chains.</summary>
    internal static EffectiveRunProperties ResolveAll(TextQuery query)
    {
        Chains chains = s_chains.Value;
        EffectiveValue<TextFont?> symbol = chains.Symbol.Resolve(query);
        return new EffectiveRunProperties(query)
        {
            Size = chains.Size.Resolve(query).Value,
            Bold = chains.Bold.Resolve(query).Value,
            Italic = chains.Italic.Resolve(query).Value,
            Underline = chains.Underline.Resolve(query).Value,
            Strike = chains.Strike.Resolve(query).Value,
            Caps = chains.Caps.Resolve(query).Value,
            Spacing = chains.Spacing.Resolve(query).Value,
            KerningMinSize = chains.Kerning.Resolve(query).Value,
            Baseline = chains.Baseline.Resolve(query).Value,
            Language = chains.Language.Resolve(query).Value,
            AlternateLanguage = chains.AlternateLanguage.Resolve(query).Value,
            Latin = ResolveFont(chains.Latin, query),
            EastAsian = ResolveFont(chains.EastAsian, query),
            ComplexScript = ResolveFont(chains.ComplexScript, query),
            Symbol = symbol.Value is { } font ? TextFontResolver.Resolve(font, symbol.Source, query.Scope.Theme) : null,
            Fill = chains.Fill.Resolve(query).Value,
            Outline = chains.Outline.Resolve(query).Value,
            Effects = chains.Effects.Resolve(query).Value,
            Highlight = chains.Highlight.Resolve(query).Value,
            UnderlineLine = chains.UnderlineLine.Resolve(query).Value,
            UnderlineFill = chains.UnderlineFill.Resolve(query).Value,
            ClickHyperlink = chains.ClickHyperlink.Resolve(query).Value,
            HoverHyperlink = chains.HoverHyperlink.Resolve(query).Value,
            RightToLeft = chains.RightToLeft.Resolve(query).Value,
            Kumimoji = chains.Kumimoji.Resolve(query).Value,
            NormalizeHeight = chains.NormalizeHeight.Resolve(query).Value,
            NoProof = chains.NoProof.Resolve(query).Value,
        };
    }

    /// <summary>Gets whether neither a run nor anything it inherits from declares a language, so that only the built-in default is left.</summary>
    internal static bool HasDefaultLanguage(Paragraph paragraph, Run run)
    {
        return s_chains.Value.Language.Resolve(TextQuery.Of(paragraph, run.Properties)).Source == SourceLevel.BuiltInDefault;
    }

    internal static EffectiveExplanation Explain(RunProperty property, TextQuery query)
    {
        Chains chains = s_chains.Value;
        return property switch
        {
            RunProperty.Size => chains.Size.Explain(query),
            RunProperty.Bold => chains.Bold.Explain(query),
            RunProperty.Italic => chains.Italic.Explain(query),
            RunProperty.Underline => chains.Underline.Explain(query),
            RunProperty.Strike => chains.Strike.Explain(query),
            RunProperty.Caps => chains.Caps.Explain(query),
            RunProperty.Spacing => chains.Spacing.Explain(query),
            RunProperty.KerningMinSize => chains.Kerning.Explain(query),
            RunProperty.Baseline => chains.Baseline.Explain(query),
            RunProperty.Language => chains.Language.Explain(query),
            RunProperty.AlternateLanguage => chains.AlternateLanguage.Explain(query),
            RunProperty.Latin => chains.Latin.Explain(query),
            RunProperty.EastAsian => chains.EastAsian.Explain(query),
            RunProperty.ComplexScript => chains.ComplexScript.Explain(query),
            RunProperty.Symbol => chains.Symbol.Explain(query),
            RunProperty.Fill => chains.Fill.Explain(query),
            RunProperty.Outline => chains.Outline.Explain(query),
            RunProperty.Effects => chains.Effects.Explain(query),
            RunProperty.Highlight => chains.Highlight.Explain(query),
            RunProperty.UnderlineLine => chains.UnderlineLine.Explain(query),
            RunProperty.UnderlineFill => chains.UnderlineFill.Explain(query),
            RunProperty.ClickHyperlink => chains.ClickHyperlink.Explain(query),
            RunProperty.HoverHyperlink => chains.HoverHyperlink.Explain(query),
            RunProperty.RightToLeft => chains.RightToLeft.Explain(query),
            RunProperty.Kumimoji => chains.Kumimoji.Explain(query),
            RunProperty.NormalizeHeight => chains.NormalizeHeight.Explain(query),
            RunProperty.NoProof => chains.NoProof.Explain(query),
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

    private sealed class Chains
    {
        internal TextPropertyChain<Length> Size { get; } = Value(RunProperty.Size, static run => run.Size, TextDefaults.Size);
        internal TextPropertyChain<bool> Bold { get; } = Flag(RunProperty.Bold, static run => run.Bold, static level => level.Bold);
        internal TextPropertyChain<bool> Italic { get; } = Flag(RunProperty.Italic, static run => run.Italic, static level => level.Italic);
        internal TextPropertyChain<TextUnderline> Underline { get; } = Value(RunProperty.Underline, static run => run.Underline, TextUnderline.None);
        internal TextPropertyChain<TextStrike> Strike { get; } = Value(RunProperty.Strike, static run => run.Strike, TextStrike.None);
        internal TextPropertyChain<TextCaps> Caps { get; } = Value(RunProperty.Caps, static run => run.Caps, TextCaps.None);
        internal TextPropertyChain<Length> Spacing { get; } = Value(RunProperty.Spacing, static run => run.Spacing, Length.Zero);
        internal TextPropertyChain<Length> Kerning { get; } = Value(RunProperty.KerningMinSize, static run => run.KerningMinSize, Length.Zero);
        internal TextPropertyChain<Ratio> Baseline { get; } = Value(RunProperty.Baseline, static run => run.Baseline, Ratio.Zero);
        internal TextPropertyChain<string> Language { get; } = TextChain.Run(
            RunProperty.Language, ResolutionChain.Reference<RunProperties, string>(static run => run.Language), static query => query.Scope.Language);

        internal TextPropertyChain<string?> AlternateLanguage { get; } = Optional(RunProperty.AlternateLanguage, static run => run.AlternateLanguage);
        internal TextPropertyChain<TextFont> Latin { get; } =
            Font(RunProperty.Latin, static run => run.Latin, static level => level.Latin, static level => level.Latin, TextDefaults.Latin);

        internal TextPropertyChain<TextFont> EastAsian { get; } =
            Font(RunProperty.EastAsian, static run => run.EastAsian, static level => level.EastAsian, static level => level.EastAsian, TextDefaults.EastAsian);

        internal TextPropertyChain<TextFont> ComplexScript { get; } =
            Font(RunProperty.ComplexScript, static run => run.ComplexScript, static level => level.ComplexScript, static level => level.ComplexScript, TextDefaults.ComplexScript);

        internal TextPropertyChain<TextFont?> Symbol { get; } = Optional(RunProperty.Symbol, static run => run.Symbol);
        internal TextPropertyChain<Fill> Fill { get; } = TextChain.Run(
            RunProperty.Fill,
            ResolutionChain.Reference<RunProperties, Fill>(static run => run.Fill),
            static _ => TextDefaults.Fill,
            static query => TextChain.FromLevel<Fill>(query.Scope.Table is not null, query.Scope.Table?.Color is { } color ? new SolidFill(color) : null, query.Scope.Table?.Source),
            static query => TextChain.FromLevel(query.Scope.ShapeStyle is not null, query.Scope.ShapeStyle?.Fill, query.Scope.ShapeStyle?.Node));

        internal TextPropertyChain<LineProperties?> Outline { get; } = Optional(RunProperty.Outline, static run => run.Outline);
        internal TextPropertyChain<EffectProperties?> Effects { get; } = Optional(RunProperty.Effects, static run => run.Effects);
        internal TextPropertyChain<ColorSpec?> Highlight { get; } = Optional(RunProperty.Highlight, static run => run.Highlight);
        internal TextPropertyChain<UnderlineLine> UnderlineLine { get; } = TextChain.Run(
            RunProperty.UnderlineLine, ResolutionChain.Reference<RunProperties, UnderlineLine>(static run => run.UnderlineLine), static _ => TextDefaults.UnderlineLine);

        internal TextPropertyChain<UnderlineFill> UnderlineFill { get; } = TextChain.Run(
            RunProperty.UnderlineFill, ResolutionChain.Reference<RunProperties, UnderlineFill>(static run => run.UnderlineFill), static _ => TextDefaults.UnderlineFill);

        internal TextPropertyChain<Hyperlink?> ClickHyperlink { get; } =
            TextChain.Item(RunProperty.ClickHyperlink, TextChain.Optional<RunProperties, Hyperlink>(static run => run.ClickHyperlink), null);

        internal TextPropertyChain<Hyperlink?> HoverHyperlink { get; } =
            TextChain.Item(RunProperty.HoverHyperlink, TextChain.Optional<RunProperties, Hyperlink>(static run => run.HoverHyperlink), null);

        internal TextPropertyChain<bool> RightToLeft { get; } = Value(RunProperty.RightToLeft, static run => run.RightToLeft, false);
        internal TextPropertyChain<bool> Kumimoji { get; } = Value(RunProperty.Kumimoji, static run => run.Kumimoji, false);
        internal TextPropertyChain<bool> NormalizeHeight { get; } = Value(RunProperty.NormalizeHeight, static run => run.NormalizeHeight, false);
        internal TextPropertyChain<bool> NoProof { get; } = Value(RunProperty.NoProof, static run => run.NoProof, false);
    }
}
