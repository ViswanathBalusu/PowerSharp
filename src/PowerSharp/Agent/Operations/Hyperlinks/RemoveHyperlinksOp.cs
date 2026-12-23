// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Hyperlinks;

/// <summary>Which actions are removed.</summary>
[JsonConverter(typeof(HyperlinkTriggersConverter))]
public enum HyperlinkTriggers
{
    /// <summary>Both.</summary>
    Any,

    /// <summary>Click actions.</summary>
    Click,

    /// <summary>Hover actions.</summary>
    Hover,
}

internal sealed class HyperlinkTriggersConverter() : JsonStringEnumConverter<HyperlinkTriggers>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Removes the hyperlinks of the deck, or of pages, shapes and text (<c>removeHyperlinks</c>, FR-DOM-402).</summary>
public sealed record RemoveHyperlinksOperation() : DeckOperation("removeHyperlinks")
{
    /// <summary>Gets <c>deck</c> or the refs.</summary>
    public required PreservedContentScopeJson Scope { get; init; }

    /// <summary>Gets the actions that are removed; both by default.</summary>
    public HyperlinkTriggers? Trigger { get; init; }
}

/// <summary>Validates and applies <c>removeHyperlinks</c>.</summary>
internal static class RemoveHyperlinksOps
{
    private const int MaxRefs = 1000;

    public static void Validate(RemoveHyperlinksOperation operation, ValidationContext context)
    {
        if (operation.Scope.Refs is not { } refs)
        {
            return;
        }

        if (refs.Count is 0 or > MaxRefs)
        {
            _ = context.CheckRange<int>(refs.Count, 1, MaxRefs, "/scope");
            return;
        }

        for (int i = 0; i < refs.Count; i++)
        {
            string pointer = "/scope/" + i.ToString(CultureInfo.InvariantCulture);
            if (IsRange(context.Presentation, context.Aliases, context.OperationIndex, refs[i]))
            {
                _ = TextTargets.TryText(context, refs[i], pointer, out _);
            }
            else if (context.TryResolveTarget(refs[i], pointer, out object? node) && node is not (SlideBase or Shape or TextBody or Paragraph))
            {
                context.Report(PsaCodes.WrongTargetKind, pointer, "Hyperlinks are removed from pages, shapes and text.", null, ["a page", "a shape", "text"], node.GetType().Name, "Give a slide, shape or text ref, or the scope deck.");
            }
        }
    }

    public static void Apply(RemoveHyperlinksOperation operation, ApplyContext context)
    {
        HyperlinkTrigger? trigger = operation.Trigger switch
        {
            HyperlinkTriggers.Click => HyperlinkTrigger.Click,
            HyperlinkTriggers.Hover => HyperlinkTrigger.Hover,
            _ => null,
        };
        if (operation.Scope.Refs is not { } refs)
        {
            context.ReportChanging(ElementRef.Deck);
            if (context.Presentation.Hyperlinks.RemoveAll(trigger) > 0)
            {
                context.ReportChanged(ElementRef.Deck);
            }

            return;
        }

        foreach (string target in refs)
        {
            if (IsRange(context.Presentation, context.Aliases, context.OperationIndex, target))
            {
                TextRefTarget text = TextTargets.Text(context, target);
                RichText.TextRange range = TextTargets.RangeOf(text);
                foreach (HyperlinkTrigger each in trigger is { } only ? [only] : (HyperlinkTrigger[])[HyperlinkTrigger.Click, HyperlinkTrigger.Hover])
                {
                    range.SetHyperlinkOf(each, null);
                }

                context.ReportChanged(TextTargets.RefOf((ModelNode?)text.Paragraph ?? text.Body!));
                continue;
            }

            object node = context.ResolveTarget<object>(target);
            var reference = ElementRef.Of((ModelNode)node);
            context.ReportChanging(reference);
            IEnumerable<HyperlinkUse> uses = node switch
            {
                SlideBase page => HyperlinkQuery.OfPage(page, trigger),
                Shape shape => HyperlinkQuery.OfSubtree(shape, trigger),
                TextBody body => HyperlinkQuery.OfTextBody(body, trigger),
                _ => HyperlinkQuery.OfTextBody((TextBody)((Paragraph)node).Parent!, trigger).Where(use => IsIn(use.Container, (Paragraph)node)),
            };
            HyperlinkUse[] found = [.. uses];
            foreach (HyperlinkUse use in found)
            {
                HyperlinkQuery.SetSlot(use.Container, use.Trigger, null);
            }

            if (found.Length > 0)
            {
                context.ReportChanged(reference);
            }
        }
    }

    private static bool IsRange(Presentation presentation, BatchAliases aliases, int index, string target)
    {
        return TextTargets.Parse(presentation, aliases, index, target) is { Range: not null };
    }

    private static bool IsIn(ModelNode node, Paragraph paragraph)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, paragraph))
            {
                return true;
            }
        }

        return false;
    }
}
