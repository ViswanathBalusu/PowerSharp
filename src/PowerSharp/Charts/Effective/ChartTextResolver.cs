// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Charts;

/// <summary>
/// The levels of a text of a chart (spec 16 section 6.1): the element's own <c>c:txPr</c>, those of the elements that it inherits from, that of the chart space and the defaults. They take the places of the list styles in the
/// chains of chapter 11.
/// </summary>
internal sealed class ChartTextLevels
{
    private readonly ParagraphProperties? _own;
    private readonly ParagraphProperties? _parent;
    private readonly ParagraphProperties? _next;
    private readonly ParagraphProperties? _space;
    private readonly ParagraphProperties _defaults;
    private readonly ParagraphProperties? _bareDefaults;

    // The defaults of bare text are given for rich text whose first paragraph has no defaults; they then hold for all of its paragraphs.
    internal ChartTextLevels(
        ParagraphProperties? own, ParagraphProperties? parent, ParagraphProperties? next, ParagraphProperties? space, ParagraphProperties defaults, ParagraphProperties? bareDefaults)
    {
        _own = own;
        _parent = parent;
        _next = next;
        _space = space;
        _defaults = defaults;
        _bareDefaults = bareDefaults;
    }

    /// <summary>Gets the properties that take the place of a level of chapter 11.</summary>
    internal ParagraphProperties? Get(SourceLevel level)
    {
        if (_bareDefaults is not null)
        {
            return level == SourceLevel.PresentationDefault ? _bareDefaults : null;
        }

        return level switch
        {
            SourceLevel.ListStyle => _own,
            SourceLevel.Layout => _parent,
            SourceLevel.Master => _next,
            SourceLevel.MasterTextStyle => _space,
            _ => _defaults,
        };
    }

    /// <summary>Gives a level the name that it has in a chart.</summary>
    internal static SourceLevel NameOf(SourceLevel level)
    {
        return level switch
        {
            SourceLevel.ListStyle => SourceLevel.Declared,
            SourceLevel.Layout or SourceLevel.Master or SourceLevel.MasterTextStyle => SourceLevel.Inherited,
            SourceLevel.PresentationDefault => SourceLevel.BuiltInDefault,
            _ => level,
        };
    }

    /// <summary>Gives the steps of an explanation the names that they have in a chart. The default of chapter 11 goes when a chart has one of its own.</summary>
    internal static EffectiveExplanation Rename(EffectiveExplanation explanation)
    {
        List<EffectiveExplanationStep> steps = [];
        bool hasDefault = false;
        foreach (EffectiveExplanationStep step in explanation.Steps)
        {
            if (step.Level == SourceLevel.BuiltInDefault && hasDefault)
            {
                continue;
            }

            hasDefault |= step is { Level: SourceLevel.PresentationDefault, State: EffectiveStepState.Declared };
            if (step.Level != SourceLevel.PresentationDefault || step.State == EffectiveStepState.Declared)
            {
                steps.Add(new EffectiveExplanationStep(NameOf(step.Level), step.Node, step.State, step.Value, step.IsEffective));
            }
        }

        return new EffectiveExplanation(explanation.Property, [.. steps], steps.FindIndex(static step => step.IsEffective));
    }
}

/// <summary>Resolves the text of charts (spec 16 sections 6.1 and 6.3, FR-CHM-196) through the chains of chapter 11.</summary>
internal static class ChartTextResolver
{
    /// <summary>Makes the scope of a text body that a chart element owns: rich text, or the body behind a <see cref="ChartTextFormat"/>.</summary>
    internal static TextScope Scope(TextBody body, ChartElement owner)
    {
        return owner is ChartTextFormat format
            ? Scope(format.Parent as ChartElement, isRich: false, null)
            : Scope(owner is ChartText ? owner.Parent as ChartElement : owner, isRich: true, body);
    }

    /// <summary>Resolves the run properties of text that has nothing but the format of an element.</summary>
    internal static EffectiveRunProperties Resolve(ChartTextFormat format)
    {
        return RunChains.Resolve(new TextQuery(Scope(format.Text, format), 0, null, null));
    }

    private static TextScope Scope(ChartElement? element, bool isRich, TextBody? body)
    {
        Chart? chart = element?.ChartOrNull;
        var appearance = ChartAppearance.Of(chart);
        ChartTextRole role = ChartInheritanceChains.TextRoleOf(element);
        (ChartTextFormat? own, ChartTextFormat? parent, ChartTextFormat? next) = ChartInheritanceChains.TextFormatsOf(element);
        ChartTextFormat? space = ReferenceEquals(own, chart?.TextFormat) ? null : chart?.TextFormat;
        return new TextScope
        {
            OwnBody = body?.Properties ?? own?.Body,
            Theme = appearance.Theme,
            Language = chart?.EditingLanguage ?? chart?.FindAncestor<SlideBase>()?.HomePresentation.TextOptions.DefaultLanguage ?? TextDefaults.Language,
            Chart = new ChartTextLevels(
                own?.Paragraph,
                parent?.Paragraph,
                next?.Paragraph,
                role == ChartTextRole.ChartTitle ? Enlarged(space) : space?.Paragraph,
                ChartTextDefaults.Of(role, appearance.Style, appearance.IsOffice2007),
                isRich && !HasDefaults(body) ? ChartTextDefaults.OfBareText(appearance.Style) : null),
        };
    }

    // PowerPoint looks at the first paragraph only.
    private static bool HasDefaults(TextBody? body)
    {
        return body is { Paragraphs.Count: > 0 } && body.Paragraphs[0].Properties.DefaultRunPropertiesOrNull is not null;
    }

    // The title of a chart is larger than the size that the chart space declares.
    private static ParagraphProperties? Enlarged(ChartTextFormat? space)
    {
        if (space?.DefaultRun.Size is not { } size)
        {
            return space?.Paragraph;
        }

        var body = new TextBody();
        space.CopyTo(body);
        ParagraphProperties properties = body.Paragraphs[0].Properties;
        properties.DefaultRunProperties.Size = size * ChartTextDefaults.TitleScale.ToFraction();
        return properties;
    }
}