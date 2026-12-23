// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.AgentInterface.Operations.Fonts;

/// <summary>Writes another typeface wherever one is named (spec 12 section 12.3, FR-LYT-395, FR-LYT-452).</summary>
public sealed record ReplaceFontOperation() : DeckOperation("replaceFont")
{
    /// <summary>Gets the ref of a slide, shape, table cell, text or paragraph, or <see langword="null"/> for the whole deck with its layouts and masters.</summary>
    public string? Target { get; init; }

    /// <summary>Gets several refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the typeface to replace, compared without regard to case.</summary>
    public required string From { get; init; }

    /// <summary>Gets the typeface to write.</summary>
    public required string To { get; init; }

    /// <summary>Gets the slots to rewrite: <c>latin</c>, <c>eastAsian</c>, <c>complexScript</c> and <c>symbol</c>; all when left out.</summary>
    public IReadOnlyList<string>? Slots { get; init; }

    /// <summary>Gets whether the theme fonts are rewritten.</summary>
    public bool IncludeTheme { get; init; }

    /// <summary>Gets whether equations are rewritten; <see langword="true"/> when left out.</summary>
    public bool? IncludeMath { get; init; }

    /// <summary>Gets whether shapes whose text is locked are changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class ReplaceFontOperations
{
    private static readonly Dictionary<string, FontSlot> s_slots = new(StringComparer.Ordinal)
    {
        ["latin"] = FontSlot.Latin,
        ["eastAsian"] = FontSlot.EastAsian,
        ["complexScript"] = FontSlot.ComplexScript,
        ["symbol"] = FontSlot.Symbol,
    };

    public static void Validate(ReplaceFontOperation operation, ValidationContext context)
    {
        bool valid = FontEmbeddingOperations.CheckName(context, operation.From, "/from") & FontEmbeddingOperations.CheckName(context, operation.To, "/to");
        TextFormatChecks.Names(context, operation.Slots, s_slots.Keys, "/slots");
        var nodes = new List<object>();
        if (operation.Target is null && operation.Targets is null)
        {
            nodes.Add(context.Presentation);
        }
        else if (TextTargets.List(context, operation.Target, operation.Targets) is { } targets)
        {
            foreach ((string target, string pointer) in targets)
            {
                if (!TextTargets.RefuseRange(context, target, pointer) || !context.TryResolveTarget(target, pointer, out object? node))
                {
                    valid = false;
                }
                else if (!FontReplacer.CanVisit(node))
                {
                    TextTargets.ReportNoText(context, node, pointer, "a paragraph, text, cell, shape, slide or deck ref");
                    valid = false;
                }
                else
                {
                    nodes.Add(node);
                }
            }
        }
        else
        {
            valid = false;
        }

        if (!valid || context.HasErrors)
        {
            return;
        }

        FontReplacer counted = Count(operation, nodes);
        if (counted.Count == 0)
        {
            FontOperationErrors.Unused(context, operation.From, operation.Target);
        }

        foreach (ModelNode node in counted.Changed.OfType<RichText.TextBody>())
        {
            if (!TextTargets.CheckLock(context, node, operation.OverrideLocks, "/target"))
            {
                return;
            }
        }
    }

    public static void Apply(ReplaceFontOperation operation, ApplyContext context)
    {
        List<object> nodes = operation.Target is null && operation.Targets is null
            ? [context.Presentation]
            : [.. TextTargets.List(operation.Target, operation.Targets).Select(context.ResolveReference<object>)];
        List<ElementRef> changed = [.. Count(operation, nodes).Changed.Select(RefOf).Distinct()];
        foreach (ElementRef reference in changed)
        {
            if (reference != ElementRef.Deck)
            {
                context.ReportChanging(reference);
            }
        }

        var replacer = new FontReplacer(operation.From, operation.To, Options(operation));
        foreach (object node in nodes)
        {
            replacer.Visit(node);
        }

        foreach (ElementRef reference in changed)
        {
            context.ReportChanged(reference);
        }
    }

    private static FontReplacer Count(ReplaceFontOperation operation, List<object> nodes)
    {
        var replacer = new FontReplacer(operation.From, operation.To, Options(operation), countOnly: true);
        foreach (object node in nodes)
        {
            replacer.Visit(node);
        }

        return replacer;
    }

    private static FontReplacementOptions Options(ReplaceFontOperation operation)
    {
        return new FontReplacementOptions
        {
            Slots = operation.Slots is { } slots ? [.. slots.Where(s_slots.ContainsKey).Select(static slot => s_slots[slot])] : null,
            IncludeTheme = operation.IncludeTheme,
            IncludeMath = operation.IncludeMath ?? true,
        };
    }

    private static ElementRef RefOf(object node)
    {
        return ElementRef.TryOf(node, out ElementRef? reference) ? reference : ElementRef.Deck;
    }
}
