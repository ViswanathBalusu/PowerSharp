// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formatting;

/// <summary>
/// What a formatting chain is resolved for: the declared formatting of a shape and of its placeholders, the style entries of the theme and the page. It is a detached
/// node, so nothing is cached under it. Building it reads the model and creates nothing in it.
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal sealed class FormatQuery : ModelNode
{
    private FormatQuery()
    {
    }

    /// <summary>Gets the shape, or <see langword="null"/> for formatting that no shape owns.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal Shape? Shape { get; private init; }

    /// <summary>Gets the page whose theme and background count: the page that is drawn.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal SlideBase? Page { get; private init; }

    internal ModelNode? Own { get; private init; }

    internal ModelNode? Layout { get; private init; }

    internal ModelNode? Master { get; private init; }

    internal ShapeStyleReference? Style { get; private init; }

    internal Fill? StyleFill { get; private init; }

    internal LineProperties? StyleLine { get; private init; }

    internal EffectStyle? StyleEffect { get; private init; }

    /// <summary>Makes the query of a shape as it is drawn on <paramref name="page"/>, or on its own page.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static FormatQuery Of(Shape shape, SlideBase? page)
    {
        page ??= shape.FindAncestor<SlideBase>();
        PlaceholderChainLinks links = shape.Placeholder is null ? PlaceholderChainLinks.Empty : PlaceholderChain.GetLinks(shape);
        ShapeStyleReference? style = StyleReferenceResolution.Find(shape, links);
        EffectiveTheme? theme = style is null ? null : page?.GetEffectiveTheme();
        return new FormatQuery
        {
            Shape = shape,
            Page = page,
            Own = FormatOf(shape),
            Layout = links.Layout is { } layout ? FormatOf(layout) : null,
            Master = links.Master is { } master ? FormatOf(master) : null,
            Style = style,
            StyleFill = theme is null ? null : StyleReferenceResolution.Fill(theme, style!.Fill),
            StyleLine = theme is null ? null : StyleReferenceResolution.Line(theme, style!.Line),
            StyleEffect = theme is null ? null : StyleReferenceResolution.Effect(theme, style!.Effect),
        };
    }

    /// <summary>Makes the query of declared formatting that no shape owns: it has no placeholders and no style.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    // For a format whose inherited values and style are resolved by another area, such as the shapes of a diagram (spec 18 section 6.5).
    internal static FormatQuery OfStyle(
        ModelNode? own, ModelNode? inherited, ShapeStyleReference? style, Fill? fill, LineProperties? line, EffectStyle? effect, ModelNode? inheritedNext = null)
    {
        return new FormatQuery { Own = own, Layout = inherited, Master = inheritedNext, Style = style, StyleFill = fill, StyleLine = line, StyleEffect = effect };
    }

    internal static FormatQuery Of(ModelNode format)
    {
        return new FormatQuery { Own = format };
    }

    /// <summary>Gets the declared formatting of a shape without creating it.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static ModelNode? FormatOf(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => auto.FormatOrNull,
            Connector connector => connector.FormatOrNull,
            PictureFrame picture => picture.FormatOrNull,
            GroupShape group => group.FormatOrNull,
            ZoomFrame zoom => zoom.FormatOrNull,
            _ => null,
        };
    }
}

/// <summary>
/// The one resolver of effective fill, line, effects and 3D (FR-FMT-200, spec 10 section 6.1): declared, layout placeholder, master placeholder, style reference and
/// built-in default. It needs nothing of rendering (IR-FMT-009).
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class FormatResolver
{
    /// <summary>Builds the chain of one property: what a level declares, and what the style reference gives.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static ResolutionChain<FormatQuery, T> ReferenceChain<T>(string property, Func<ModelNode, T?> declared, Func<FormatQuery, T?> style, T builtInDefault)
        where T : class?
    {
        return Chain<T>(
            property,
            (ModelNode node, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T value) =>
            {
                value = declared(node)!;
                return value is not null;
            },
            query => style(query) is { } value ? LevelResult<T>.Declared(value, query.Style) : LevelResult<T>.Absent,
            builtInDefault);
    }

    /// <summary>Builds the chain of one property of a value type.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static ResolutionChain<FormatQuery, T> ValueChain<T>(string property, Func<ModelNode, T?> declared, Func<FormatQuery, T?> style, T builtInDefault)
        where T : struct
    {
        return Chain(
            property,
            ResolutionChain.Nullable(declared),
            query => style(query) is { } value ? LevelResult<T>.Declared(value, query.Style) : LevelResult<T>.Absent,
            builtInDefault);
    }

    internal static EffectiveShapeFormat Resolve(FormatQuery query)
    {
        return new EffectiveShapeFormat(
            FillResolution.Resolve(query),
            LineResolution.Resolve(query),
            EffectResolution.Resolve(query),
            ThreeDResolution.ResolveScene(query),
            ThreeDResolution.ResolveShape(query));
    }

    /// <summary>Explains one property: what every level of its chain declares.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    internal static EffectiveExplanation Explain(FormatQuery query, ShapeFormatProperty property)
    {
        return property switch
        {
            ShapeFormatProperty.Fill => FillResolution.Explain(query),
            ShapeFormatProperty.Effects => EffectResolution.Explain(query),
            ShapeFormatProperty.Scene3D => ThreeDResolution.ExplainScene(query),
            ShapeFormatProperty.Shape3D => ThreeDResolution.ExplainShape(query),
            _ => LineResolution.Explain(query, property),
        };
    }

    private static ResolutionChain<FormatQuery, T> Chain<T>(string property, DeclaredValueReader<ModelNode, T> declared, LevelLookup<FormatQuery, T> style, T builtInDefault)
    {
        return new ResolutionChain<FormatQuery, T>(
            property,
            builtInDefault,
            ResolutionStep<FormatQuery, T>.FromLevel(new LevelProvider<FormatQuery, ModelNode>(SourceLevel.Declared, static query => query.Own), declared),
            ResolutionStep<FormatQuery, T>.FromLevel(new LevelProvider<FormatQuery, ModelNode>(SourceLevel.Layout, static query => query.Layout), declared),
            ResolutionStep<FormatQuery, T>.FromLevel(new LevelProvider<FormatQuery, ModelNode>(SourceLevel.Master, static query => query.Master), declared),
            new ResolutionStep<FormatQuery, T>(SourceLevel.ShapeStyle, style));
    }
}
