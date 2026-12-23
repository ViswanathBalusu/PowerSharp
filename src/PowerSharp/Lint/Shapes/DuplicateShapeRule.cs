// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Shapes;

/// <summary>PSL0907: a shape that lies exactly on another one that looks the same.</summary>
/// <remarks>Shapes of one parent with the same kind, frame and text are candidates; what <see cref="DeckView"/> tells of them at full detail decides.</remarks>
internal sealed class DuplicateShapeRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0907", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        var groups = new Dictionary<(object?, ShapeKind, ShapeFrame, string), List<Shape>>();
        foreach (Shape shape in ShapeRules.AllOf(context))
        {
            if (shape is GroupShape || shape.IsHidden || shape.Placeholder is not null)
            {
                continue;
            }

            (object?, ShapeKind, ShapeFrame, string) key = (shape.Parent, shape.Kind, shape.GetEffectiveFrame().Value, ShapeRules.Text(shape));
            if (!groups.TryGetValue(key, out List<Shape>? same))
            {
                groups.Add(key, same = []);
            }

            same.Add(shape);
        }

        Dictionary<ElementRef, DeckViewNode>? nodes = null;
        foreach (List<Shape> same in groups.Values)
        {
            if (same.Count < 2)
            {
                continue;
            }

            context.CancellationToken.ThrowIfCancellationRequested();
            nodes ??= Describe(context);
            var seen = new Dictionary<string, ElementRef>(StringComparer.Ordinal);
            foreach (Shape shape in same)
            {
                var reference = ElementRef.Of(shape);
                if (!nodes.TryGetValue(reference, out DeckViewNode? node))
                {
                    continue;
                }

                string look = Look(node);
                if (seen.TryGetValue(look, out ElementRef? below))
                {
                    context.Report(
                        reference,
                        "It duplicates " + below + ".",
                        suggestedOps: ShapeRules.IsLocked(shape, ShapeLockFlags.Select) ? null : [new DeleteElementOperation { Targets = [reference.ToString()] }]);
                }
                else
                {
                    seen.Add(look, reference);
                }
            }
        }
    }

    private static Dictionary<ElementRef, DeckViewNode> Describe(LintContext context)
    {
        DeckView view = context.Presentation.Describe(new DescribeOptions(DetailLevel.Full, [ElementRef.Of(context.Slide)], IncludeNotes: false, IncludeHidden: true));
        var nodes = new Dictionary<ElementRef, DeckViewNode>();
        Collect(view.Deck, nodes);
        return nodes;
    }

    private static void Collect(DeckViewNode node, Dictionary<ElementRef, DeckViewNode> nodes)
    {
        _ = nodes.TryAdd(node.Ref, node);
        foreach ((_, DeckViewValue value) in node.Fields)
        {
            if (value.Kind == DeckViewValueKind.Array)
            {
                foreach (DeckViewValue item in value.AsArray())
                {
                    if (item.Kind == DeckViewValueKind.Node)
                    {
                        Collect(item.AsNode(), nodes);
                    }
                }
            }
        }
    }

    // What the view tells, without what tells the two shapes apart by identity.
    private static string Look(DeckViewNode node)
    {
        string own = node.Ref.ToString();
        var text = new StringBuilder();
        foreach ((DeckViewField field, DeckViewValue value) in node.Fields)
        {
            if (field.Name is not ("name" or "zOrder" or "paintOrder" or "title" or "altText" or "creationId"))
            {
                _ = text.Append(field.Name).Append('=').Append(value.ToString().Replace(own, string.Empty, StringComparison.Ordinal)).Append(';');
            }
        }

        return text.ToString();
    }
}
