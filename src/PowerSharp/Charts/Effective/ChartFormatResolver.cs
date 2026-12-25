// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <summary>
/// The effective formatting of the elements of a chart (spec 16 section 6.1, FR-CHM-194): declared, inherited, automatic and default, through the chains of chapter 10. The parts for chart styles and color styles play no role.
/// </summary>
internal static class ChartFormatResolver
{
    private static readonly ResolutionChain<MarkerQuery, MarkerSymbol> s_symbol = new(
        "Marker.Symbol",
        static query => query.AutomaticSymbol,
        new ResolutionStep<MarkerQuery, MarkerSymbol>(SourceLevel.Declared, static query => SymbolOf(query.Own)),
        new ResolutionStep<MarkerQuery, MarkerSymbol>(SourceLevel.Inherited, static query => SymbolOf(query.Inherited)),
        new ResolutionStep<MarkerQuery, MarkerSymbol>(SourceLevel.Automatic, static query => LevelResult<MarkerSymbol>.Declared(query.AutomaticSymbol, null)));

    private static readonly ResolutionChain<MarkerQuery, int> s_size = new(
        "Marker.Size",
        AutomaticChartFormatting.DeclaredMarkerSize,
        new ResolutionStep<MarkerQuery, int>(SourceLevel.Declared, static query => SizeOf(query.Own)),
        new ResolutionStep<MarkerQuery, int>(SourceLevel.Inherited, static query => SizeOf(query.Inherited)),

        // A marker with a symbol of its own has the built-in size.
        new ResolutionStep<MarkerQuery, int>(
            SourceLevel.Automatic,
            static query => SymbolOf(query.Own).IsDeclared || SymbolOf(query.Inherited).IsDeclared ? LevelResult<int>.Absent : LevelResult<int>.Declared(query.AutomaticSize, null)));

    /// <summary>Resolves the format of an element.</summary>
    internal static EffectiveShapeFormat Resolve(ChartElementFormat format)
    {
        if (format.Parent is DataPointFormat { Parent: ChartSeries series } point)
        {
            return ResolvePoint(ChartAppearance.Of(series.ChartOrNull), series, point.Index);
        }

        return Resolve(ChartInheritanceChains.QueryOf(format));
    }

    /// <summary>Explains one property of the format of an element, level by level.</summary>
    internal static EffectiveExplanation Explain(ChartElementFormat format, ShapeFormatProperty property)
    {
        FormatQuery query = ChartInheritanceChains.QueryOf(format);
        if (format.Parent is DataPointFormat { Parent: ChartSeries series } point && AutomaticColorResolver.IsInverted(series, point.Index))
        {
            (FormatQuery fill, FormatQuery line) = ChartInheritanceChains.InvertedQueries(ChartAppearance.Of(series.ChartOrNull), series, point.Index, format);
            query = property == ShapeFormatProperty.Fill ? fill : line;
        }

        EffectiveExplanation explanation = FormatResolver.Explain(query, property);
        List<EffectiveExplanationStep> steps = [];
        int effective = 0;
        for (int i = 0; i < explanation.Steps.Count; i++)
        {
            EffectiveExplanationStep step = explanation.Steps[i];

            // An element with fewer parents has no step for the others.
            if (step.State != EffectiveStepState.Absent || step.Level == SourceLevel.ShapeStyle)
            {
                effective = step.IsEffective ? steps.Count : effective;
                steps.Add(new EffectiveExplanationStep(NameOf(step.Level), OwnerOf(step.Node), step.State, step.Value, step.IsEffective));
            }
        }

        return new EffectiveExplanation(explanation.Property, [.. steps], effective);
    }

    /// <summary>Resolves the format of a point, which may have no format of its own.</summary>
    internal static EffectiveShapeFormat ResolvePoint(ChartAppearance appearance, ChartSeries series, int point)
    {
        ChartElementFormat? own = series.PointFormatList.Find(point)?.Format;
        if (!AutomaticColorResolver.IsInverted(series, point))
        {
            return Resolve(ChartInheritanceChains.PointQuery(appearance, series, point, own));
        }

        (FormatQuery fill, FormatQuery line) = ChartInheritanceChains.InvertedQueries(appearance, series, point, own);
        return Resolve(line) with { Fill = Resolve(fill).Fill };
    }

    /// <summary>Resolves the marker of a series, or of a point of it.</summary>
    /// <returns>The marker, or <see langword="null"/> when the kind of the group has none.</returns>
    internal static EffectiveMarker? ResolveMarker(ChartAppearance appearance, ChartSeries series, int? point)
    {
        if (!AutomaticColorResolver.IsDrawnAsLines(series.GroupOrNull))
        {
            return null;
        }

        Marker? own = point is { } index ? series.PointFormatList.Find(index)?.Marker : series.Marker;
        Marker? inherited = point is null ? null : series.Marker;
        bool isVaried = point is not null && appearance.Chart is { } chart && series.GroupOrNull is { } group && AutomaticColorResolver.VariesByPoint(chart, group);
        MarkerSymbol symbol = AutomaticChartFormatting.MarkerSymbolOf(isVaried ? point.GetValueOrDefault() : series.Index);
        var query = new MarkerQuery(own, inherited, symbol, AutomaticChartFormatting.MarkerSizeOf(Resolve(series.Format).Line.Width.Value));
        ColorSpec color = point is { } position ? AutomaticColorResolver.PointColor(appearance, series, position) : AutomaticColorResolver.SeriesColor(appearance, series);
        return new EffectiveMarker(
            s_symbol.Resolve(query),
            s_size.Resolve(query),
            Resolve(ChartInheritanceChains.Query(own?.Format, inherited?.Format, null, ChartInheritanceChains.MarkerFormat(appearance, color))));
    }

    /// <summary>Resolves a query and gives its levels the names of chapter 16.</summary>
    internal static EffectiveShapeFormat Resolve(FormatQuery query)
    {
        return Map(FormatResolver.Resolve(query));
    }

    /// <summary>Turns the format of a series into that of one of its points without a format of its own: what the series declares is inherited, and the rest is replaced by the automatic format of the point.</summary>
    // From the snapshot alone, so that it does not see later changes.
    internal static EffectiveShapeFormat Inherit(EffectiveShapeFormat series, AutomaticFormat automatic)
    {
        EffectiveShapeFormat own = Resolve(ChartInheritanceChains.Query(null, null, null, automatic));
        EffectiveLine line = series.Line;
        EffectiveLine other = own.Line;
        EffectiveValue<Fill> fill = Pick(line.Fill, other.Fill);
        return new EffectiveShapeFormat(
            Pick(series.Fill, own.Fill),
            new EffectiveLine(
                LineDefaults.IsVisible(fill.Value),
                Pick(line.Width, other.Width),
                Pick(line.Cap, other.Cap),
                Pick(line.Compound, other.Compound),
                Pick(line.Alignment, other.Alignment),
                fill,
                Pick(line.Dash, other.Dash),
                Pick(line.Join, other.Join),
                Pick(line.Head, other.Head),
                Pick(line.Tail, other.Tail),
                Pick(line.Sketch, other.Sketch)),
            Pick(series.Effects, own.Effects),
            Pick(series.Scene3D, own.Scene3D),
            Pick(series.Shape3D, own.Shape3D));

        static EffectiveValue<T> Pick<T>(EffectiveValue<T> declared, EffectiveValue<T> automatic)
        {
            return declared.Source is SourceLevel.Declared or SourceLevel.Inherited ? new EffectiveValue<T>(declared.Value, SourceLevel.Inherited, declared.SourceNode) : automatic;
        }
    }

    private static EffectiveShapeFormat Map(EffectiveShapeFormat format)
    {
        EffectiveLine line = format.Line;
        return new EffectiveShapeFormat(
            Named(format.Fill),
            new EffectiveLine(
                line.IsVisible,
                Named(line.Width),
                Named(line.Cap),
                Named(line.Compound),
                Named(line.Alignment),
                Named(line.Fill),
                Named(line.Dash),
                Named(line.Join),
                Named(line.Head),
                Named(line.Tail),
                Named(line.Sketch)),
            Named(format.Effects),
            Named(format.Scene3D),
            Named(format.Shape3D));
    }

    // The chains of chapter 10 name their levels after placeholders and shape styles.
    private static SourceLevel NameOf(SourceLevel level)
    {
        return level switch
        {
            SourceLevel.Layout or SourceLevel.Master => SourceLevel.Inherited,
            SourceLevel.ShapeStyle => SourceLevel.Automatic,
            _ => level,
        };
    }

    private static ModelNode? OwnerOf(ModelNode? node)
    {
        return node is ShapeFormat { Parent: ChartElementFormat format } ? format : node;
    }

    private static LevelResult<MarkerSymbol> SymbolOf(Marker? marker)
    {
        return marker is null ? LevelResult<MarkerSymbol>.Absent
            : marker.Symbol == MarkerSymbol.Auto ? LevelResult<MarkerSymbol>.Inherit(marker) : LevelResult<MarkerSymbol>.Declared(marker.Symbol, marker);
    }

    private static LevelResult<int> SizeOf(Marker? marker)
    {
        return marker is null ? LevelResult<int>.Absent : marker.Size is { } size ? LevelResult<int>.Declared(size, marker) : LevelResult<int>.Inherit(marker);
    }

    private static EffectiveValue<T> Named<T>(EffectiveValue<T> value)
    {
        return new EffectiveValue<T>(value.Value, NameOf(value.Source), OwnerOf(value.SourceNode));
    }

    private sealed class MarkerQuery(Marker? own, Marker? inherited, MarkerSymbol symbol, int size) : ModelNode
    {
        public Marker? Own { get; } = own;

        public Marker? Inherited { get; } = inherited;

        public MarkerSymbol AutomaticSymbol { get; } = symbol;

        public int AutomaticSize { get; } = size;
    }
}
