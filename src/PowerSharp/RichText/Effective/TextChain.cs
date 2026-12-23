// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.RichText;

/// <summary>
/// The levels above the paragraphs of one text body (spec 11 section 6.1.1): the same for every paragraph and run in it, so they are looked up once for each version of the presentation.
/// </summary>
internal sealed class TextScope
{
    private static readonly EffectiveGroup<TextBody, TextScope> s_group = new("TextScope", Create);

    private readonly EffectiveRunProperties?[] _inheritedRuns = new EffectiveRunProperties?[ListStyle.LevelCount];

    /// <summary>Gets the scope of text that is in no body: the built-in defaults only.</summary>
    internal static TextScope Empty { get; } = new();

    internal ListStyle? OwnStyle { get; init; }

    internal TableTextLevel? Table { get; init; }

    internal ListStyle? LayoutStyle { get; init; }

    internal ListStyle? MasterStyle { get; init; }

    internal ShapeStyleTextLevel? ShapeStyle { get; init; }

    internal ListStyle? MasterTextStyle { get; init; }

    internal ListStyle? DefaultTextStyle { get; init; }

    internal TextBodyProperties? OwnBody { get; init; }

    internal TextBodyProperties? LayoutBody { get; init; }

    internal TextBodyProperties? MasterBody { get; init; }

    internal EffectiveTheme? Theme { get; init; }

    internal string Language { get; init; } = TextDefaults.Language;

    internal bool IsTableCell { get; init; }

    /// <summary>Gets the levels of the text of a chart, which take the place of the list styles, or <see langword="null"/>.</summary>
    internal Charts.ChartTextLevels? Chart { get; init; }

    /// <summary>
    /// Gets the version stamp of the presentation when this scope was made for one version of a body, which lets it keep <see cref="GetInheritedRun"/>, or <see langword="null"/>.
    /// </summary>
    internal PresentationVersion? Stamp { get; private init; }

    /// <summary>
    /// Gets the run properties that text of this scope inherits at a level when neither the item nor its paragraph declares any. A body has many runs and few levels, so they are
    /// resolved once for each version of the presentation.
    /// </summary>
    internal EffectiveRunProperties GetInheritedRun(int level)
    {
        // Inside a change batch the model changes and the version does not, so nothing may be kept.
        if (Stamp is not { InBatch: false } || (uint)level >= (uint)_inheritedRuns.Length)
        {
            return RunChains.ResolveAll(new TextQuery(this, level, null, null));
        }

        // The values are immutable and equal whoever computes them, so two readers that meet here do no harm.
        EffectiveRunProperties? known = Volatile.Read(ref _inheritedRuns[level]);
        if (known is null)
        {
            known = RunChains.ResolveAll(new TextQuery(this, level, null, null));
            Volatile.Write(ref _inheritedRuns[level], known);
        }

        return known;
    }

    /// <summary>Gets the scope of a body, cached while the body is in a presentation.</summary>
    internal static TextScope Of(TextBody? body)
    {
        return body is null ? Empty : s_group.Get(body);
    }

    /// <summary>Gets the scope of the text that a style in a list, such as a master text style, would format on its own: the style, then the default text style.</summary>
    internal static TextScope OfPage(SlideBase page, ListStyle style)
    {
        ListStyle? defaults = MasterStyleSelector.GetStyle(page, TextStyleSelection.PresentationDefault);
        return new TextScope
        {
            OwnStyle = style,
            DefaultTextStyle = ReferenceEquals(defaults, style) ? null : defaults,
            Theme = page.GetEffectiveTheme(),
            Language = LanguageOf(page.HomePresentation),
        };
    }

    /// <summary>Gets this scope with a style as the list style of the body, or this scope from the style on when the style is already one of its levels.</summary>
    internal TextScope StartingAt(ListStyle style)
    {
        int position = ReferenceEquals(style, OwnStyle) ? 0
            : ReferenceEquals(style, LayoutStyle) ? 1
            : ReferenceEquals(style, MasterStyle) ? 2
            : ReferenceEquals(style, MasterTextStyle) ? 3
            : ReferenceEquals(style, DefaultTextStyle) ? 4 : -1;
        return new TextScope
        {
            OwnStyle = position < 0 ? style : position == 0 ? OwnStyle : null,
            Table = position <= 0 ? Table : null,
            LayoutStyle = position <= 1 ? LayoutStyle : null,
            MasterStyle = position <= 2 ? MasterStyle : null,
            ShapeStyle = position <= 2 ? ShapeStyle : null,
            MasterTextStyle = position <= 3 ? MasterTextStyle : null,
            DefaultTextStyle = DefaultTextStyle,
            OwnBody = OwnBody,
            LayoutBody = LayoutBody,
            MasterBody = MasterBody,
            Theme = Theme,
            Language = Language,
            IsTableCell = IsTableCell,
        };
    }

    private static string LanguageOf(Presentation? presentation)
    {
        return presentation?.TextOptions.DefaultLanguage ?? TextDefaults.Language;
    }

    private static TextScope Create(TextBody body)
    {
        ModelNode? owner = body.Owner;
        if (owner is SmartArt.SmartArtPoint point)
        {
            return SmartArt.SmartArtTextStyleResolver.Scope(body, point);
        }

        if (owner is Charts.ChartElement element)
        {
            return Charts.ChartTextResolver.Scope(body, element);
        }

        var shape = owner as Shape;
        bool isCell = owner is not null && shape is null;
        SlideBase? page = null;
        for (ModelNode? node = owner; node is not null && page is null; node = node.Parent)
        {
            page = node as SlideBase;
        }

        Shape? layout = shape?.Placeholder is null ? null : PlaceholderChain.FindLayoutPlaceholder(shape);
        Shape? master = shape?.Placeholder is null ? null : PlaceholderChain.FindMasterPlaceholder(shape);
        ListStyle? masterText = null;
        ListStyle? defaults = null;
        if (page is not null)
        {
            TextStyleSelection selection = MasterStyleSelector.Select(page.Kind, shape?.Placeholder?.Type, isCell);
            ListStyle? selected = MasterStyleSelector.GetStyle(page, selection);
            if (selection == TextStyleSelection.PresentationDefault)
            {
                defaults = selected;
            }
            else
            {
                masterText = selected;
            }
        }

        return new TextScope
        {
            OwnStyle = body.ListStyle,
            Table = (owner as ITableTextLevelProvider)?.GetTableTextLevel(),
            LayoutStyle = BodyOf(layout)?.ListStyle,
            MasterStyle = BodyOf(master)?.ListStyle,
            ShapeStyle = shape is null ? null : ShapeStyleTextLevel.Of(shape),
            MasterTextStyle = masterText,
            DefaultTextStyle = defaults,
            OwnBody = body.Properties,
            LayoutBody = BodyOf(layout)?.Properties,
            MasterBody = BodyOf(master)?.Properties,
            Theme = page?.GetEffectiveTheme(),
            Language = LanguageOf(page?.HomePresentation),
            IsTableCell = isCell,
            Stamp = page?.HomePresentation?.VersionStamp,
        };
    }

    private static TextBody? BodyOf(Shape? placeholder)
    {
        return (placeholder as ITextBodyOwner)?.TextBody;
    }
}

/// <summary>
/// What a text chain is resolved for: the declared properties of an item and its paragraph, the level, and the scope of the body. It is a detached node, so nothing is ever cached under it.
/// </summary>
internal sealed class TextQuery : ModelNode
{
    internal TextQuery(TextScope scope, int level, ParagraphProperties? paragraph, RunProperties? run)
    {
        Scope = scope;
        Level = level;
        ParagraphProperties = paragraph;
        RunProperties = run;
    }

    internal TextScope Scope { get; }

    internal int Level { get; }

    internal ParagraphProperties? ParagraphProperties { get; }

    internal RunProperties? RunProperties { get; }

    internal ParagraphProperties? OwnLevel => Scope.Chart is { } chart ? chart.Get(SourceLevel.ListStyle) : LevelOf(Scope.OwnStyle);

    internal ParagraphProperties? LayoutLevel => Scope.Chart is { } chart ? chart.Get(SourceLevel.Layout) : LevelOf(Scope.LayoutStyle);

    internal ParagraphProperties? MasterLevel => Scope.Chart is { } chart ? chart.Get(SourceLevel.Master) : LevelOf(Scope.MasterStyle);

    internal ParagraphProperties? MasterTextLevel => Scope.Chart is { } chart ? chart.Get(SourceLevel.MasterTextStyle) : LevelOf(Scope.MasterTextStyle);

    internal ParagraphProperties? DefaultLevel => Scope.Chart is { } chart ? chart.Get(SourceLevel.PresentationDefault) : LevelOf(Scope.DefaultTextStyle);

    /// <summary>Makes the query of a paragraph, and of an item of it when <paramref name="run"/> is given.</summary>
    internal static TextQuery Of(Paragraph? paragraph, RunProperties? run)
    {
        return new TextQuery(TextScope.Of(paragraph?.Body), paragraph?.Level ?? 0, paragraph?.Properties, run);
    }

    internal TextQuery WithRun(RunProperties? run)
    {
        return new TextQuery(Scope, Level, ParagraphProperties, run);
    }

    /// <summary>Gets the properties of the level of this query in a list style.</summary>
    internal ParagraphProperties? LevelOf(ListStyle? style)
    {
        return OfficeDeviations.GetLevel(style, Level);
    }
}

/// <summary>A chain of a text property, with the places where a file can declare the property without effect.</summary>
internal sealed class TextPropertyChain<T>
{
    private readonly ResolutionChain<TextQuery, T> _chain;
    private readonly (SourceLevel After, ResolutionStep<TextQuery, T> Step)[] _ignored;

    internal TextPropertyChain(ResolutionChain<TextQuery, T> chain, (SourceLevel After, ResolutionStep<TextQuery, T> Step)[] ignored)
    {
        _chain = chain;
        _ignored = ignored;
    }

    internal EffectiveValue<T> Resolve(TextQuery query)
    {
        return _chain.Resolve(query);
    }

    /// <summary>Resolves the property of an item whose paragraph declares no run properties: the declaration of the item, the first step of every chain, or what the item inherits.</summary>
    /// <param name="query">The query of the item.</param>
    /// <param name="inherited">The value of the property for the same scope and level without an item.</param>
    internal T ResolveOver(TextQuery query, T inherited)
    {
        LevelResult<T> own = OwnStep(query);
        return own.IsDeclared ? own.Value : inherited;
    }

    /// <summary>Gets what the item itself declares, the first step of every chain of a run property.</summary>
    internal LevelResult<T> OwnStep(TextQuery query)
    {
        return _chain.Steps[0].Lookup(query);
    }

    /// <summary>Explains the property. A declaration without effect follows the first step of its level, as <see cref="EffectiveStepState.Ignored"/>.</summary>
    internal EffectiveExplanation Explain(TextQuery query)
    {
        EffectiveExplanation explanation = _chain.Explain(query);
        if (query.Scope.Chart is not null)
        {
            return Charts.ChartTextLevels.Rename(explanation);
        }

        var steps = new List<EffectiveExplanationStep>(explanation.Steps);
        int effective = explanation.EffectiveStepIndex;
        foreach ((SourceLevel after, ResolutionStep<TextQuery, T> step) in _ignored)
        {
            LevelResult<T> found = step.Lookup(query);
            if (!found.IsDeclared)
            {
                continue;
            }

            int position = steps.FindIndex(existing => existing.Level == after) + 1;
            steps.Insert(position, new EffectiveExplanationStep(step.Level, found.Node, EffectiveStepState.Ignored, found.Value, isEffective: false));
            if (position <= effective)
            {
                effective++;
            }
        }

        return steps.Count == explanation.Steps.Count ? explanation : new EffectiveExplanation(explanation.Property, [.. steps], effective);
    }
}

/// <summary>Builds the chains of the run and paragraph properties from the levels of spec 11 section 6.1.1, strongest first.</summary>
internal static class TextChain
{
    /// <summary>The chain of a run property (FR-TXT-131).</summary>
    internal static TextPropertyChain<T> Run<T>(
        RunProperty property,
        DeclaredValueReader<RunProperties, T> read,
        Func<TextQuery, T> builtInDefault,
        LevelLookup<TextQuery, T>? table = null,
        LevelLookup<TextQuery, T>? shapeStyle = null)
    {
        var steps = new List<ResolutionStep<TextQuery, T>>(9)
        {
            Step(SourceLevel.Declared, static query => query.RunProperties, read),
            RunStep(SourceLevel.Declared, static query => query.ParagraphProperties, read),
            RunStep(SourceLevel.ListStyle, static query => query.OwnLevel, read),
        };
        if (table is not null)
        {
            steps.Add(new ResolutionStep<TextQuery, T>(SourceLevel.ListStyle, table));
        }

        steps.Add(RunStep(SourceLevel.Layout, static query => query.LayoutLevel, read));
        steps.Add(RunStep(SourceLevel.Master, static query => query.MasterLevel, read));
        if (shapeStyle is not null)
        {
            steps.Add(new ResolutionStep<TextQuery, T>(SourceLevel.ShapeStyle, shapeStyle));
        }

        steps.Add(RunStep(SourceLevel.MasterTextStyle, static query => query.MasterTextLevel, read));
        steps.Add(RunStep(SourceLevel.PresentationDefault, static query => query.DefaultLevel, read));
        return new TextPropertyChain<T>(
            new ResolutionChain<TextQuery, T>(property.ToString(), builtInDefault, steps.ToArray()),
            Ignored(static style => style.DefaultLevel?.DefaultRunPropertiesOrNull, read));
    }

    /// <summary>The chain of a run property that only the item itself can declare; <c>a:pPr/a:defRPr</c> does not pass it on.</summary>
    internal static TextPropertyChain<T> Item<T>(RunProperty property, DeclaredValueReader<RunProperties, T> read, T builtInDefault)
    {
        return new TextPropertyChain<T>(
            new ResolutionChain<TextQuery, T>(property.ToString(), _ => builtInDefault, Step(SourceLevel.Declared, static query => query.RunProperties, read)),
            [(SourceLevel.Declared, Step(SourceLevel.Declared, static query => query.ParagraphProperties?.DefaultRunPropertiesOrNull, read))]);
    }

    /// <summary>The chain of a paragraph property (FR-TXT-132).</summary>
    internal static TextPropertyChain<T> Paragraph<T>(
        ParagraphProperty property,
        DeclaredValueReader<ParagraphProperties, T> read,
        Func<TextQuery, T> builtInDefault)
    {
        return new TextPropertyChain<T>(
            new ResolutionChain<TextQuery, T>(
                property.ToString(),
                builtInDefault,
                Step(SourceLevel.Declared, static query => query.ParagraphProperties, read),
                Step(SourceLevel.ListStyle, static query => query.OwnLevel, read),
                Step(SourceLevel.Layout, static query => query.LayoutLevel, read),
                Step(SourceLevel.Master, static query => query.MasterLevel, read),
                Step(SourceLevel.MasterTextStyle, static query => query.MasterTextLevel, read),
                Step(SourceLevel.PresentationDefault, static query => query.DefaultLevel, read)),
            Ignored(static style => style.DefaultLevel, read));
    }

    // The run properties of a paragraph or of a level. A place without a:defRPr still counts as one that declares nothing, so an explanation names it; reading it never creates the element.
    private static ResolutionStep<TextQuery, T> RunStep<T>(SourceLevel level, Func<TextQuery, ParagraphProperties?> propertiesOf, DeclaredValueReader<RunProperties, T> read)
    {
        return new ResolutionStep<TextQuery, T>(level, query =>
        {
            if (propertiesOf(query) is not { } properties)
            {
                return LevelResult<T>.Absent;
            }

            if (properties.DefaultRunPropertiesOrNull is not { } run)
            {
                return LevelResult<T>.Inherit(properties);
            }

            return read(run, out T? value) ? LevelResult<T>.Declared(value, run) : LevelResult<T>.Inherit(run);
        });
    }

    // What PowerPoint ignores (register row 5): only an explanation looks for it, so resolving costs nothing more.
    private static (SourceLevel After, ResolutionStep<TextQuery, T> Step)[] Ignored<TNode, T>(
        Func<ListStyle, TNode?> defaultLevelOf,
        DeclaredValueReader<TNode, T> read)
        where TNode : ModelNode
    {
        var steps = new List<(SourceLevel, ResolutionStep<TextQuery, T>)>(5);
        Add(SourceLevel.ListStyle, static scope => scope.OwnStyle);
        Add(SourceLevel.Layout, static scope => scope.LayoutStyle);
        Add(SourceLevel.Master, static scope => scope.MasterStyle);
        Add(SourceLevel.MasterTextStyle, static scope => scope.MasterTextStyle);
        Add(SourceLevel.PresentationDefault, static scope => scope.DefaultTextStyle);
        return [.. steps];

        void Add(SourceLevel level, Func<TextScope, ListStyle?> styleOf)
        {
            steps.Add((level, Step(level, query => styleOf(query.Scope) is { } style ? defaultLevelOf(style) : null, read)));
        }
    }

    /// <summary>A reader of a member of a value type.</summary>
    internal static DeclaredValueReader<TNode, T> Value<TNode, T>(Func<TNode, T?> read)
        where T : struct
    {
        return ResolutionChain.Nullable(read);
    }

    /// <summary>A reader of a member of a reference type, for a chain whose value may be <see langword="null"/>.</summary>
    internal static DeclaredValueReader<TNode, T?> Optional<TNode, T>(Func<TNode, T?> read)
        where T : class
    {
        return (TNode node, out T? value) =>
        {
            value = read(node);
            return value is not null;
        };
    }

    /// <summary>The result of a level that holds a value of its own instead of a properties node.</summary>
    internal static LevelResult<T> FromLevel<T>(bool exists, T? value, ModelNode? node)
        where T : class
    {
        return !exists ? LevelResult<T>.Absent : value is null ? LevelResult<T>.Inherit(node) : LevelResult<T>.Declared(value, node);
    }

    /// <summary>The result of a level that holds a value of its own instead of a properties node.</summary>
    internal static LevelResult<T> FromLevel<T>(bool exists, T? value, ModelNode? node)
        where T : struct
    {
        return !exists ? LevelResult<T>.Absent : value is { } declared ? LevelResult<T>.Declared(declared, node) : LevelResult<T>.Inherit(node);
    }

    internal static ResolutionStep<TextQuery, T> Step<TNode, T>(SourceLevel level, LevelLocator<TextQuery, TNode> locate, DeclaredValueReader<TNode, T> read)
        where TNode : ModelNode
    {
        return ResolutionStep<TextQuery, T>.FromLevel(new LevelProvider<TextQuery, TNode>(level, locate), read);
    }
}

/// <summary>
/// What an effective value explains itself with: the query it was computed for. It takes no part in the equality of the record that holds it, so equal values stay equal wherever they
/// come from.
/// </summary>
internal readonly struct ExplanationSource : IEquatable<ExplanationSource>
{
    private readonly TextQuery? _query;

    internal ExplanationSource(TextQuery query)
    {
        _query = query;
    }

    internal TextQuery Query => _query ?? throw new InvalidOperationException("The value was not resolved from text.");

    public bool Equals(ExplanationSource other)
    {
        return true;
    }

    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return obj is ExplanationSource;
    }

    public override int GetHashCode()
    {
        return 0;
    }
}
