// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Accessibility;

/// <summary>
/// Puts the shapes of slides into the order in which a sighted reader goes through them (<c>fixReadingOrder</c>, spec 40 FR-ENH-221): the title, then rows from top to bottom. The slides keep their look:
/// a shape never passes one that it overlaps, and the result names those that keep a wrong place for that reason.
/// </summary>
public sealed record FixReadingOrderOperation() : DeckOperation("fixReadingOrder")
{
    /// <summary>Gets the refs of slides to put into order, or <see langword="null"/> for every slide that the lint rule PSL3811 reports.</summary>
    public IReadOnlyList<string>? Targets { get; init; }
}

internal static class FixReadingOrderOperations
{
    public static void Validate(FixReadingOrderOperation operation, ValidationContext context)
    {
        AccessibilityTargets.Validate<Slide>(operation.Targets, context);
    }

    public static void Apply(FixReadingOrderOperation operation, ApplyContext context)
    {
        // The rule accepts slides that differ a little from the visual order, such as two columns that are read one after the other. Only who names a slide has it changed then.
        double accepted = operation.Targets is null ? ReadingOrderRule.DefaultMaxMisorderedPercent : 0;
        IEnumerable<Slide> slides = operation.Targets is { } targets
            ? targets.Select(context.ResolveReference<Slide>).Distinct<Slide>(ReferenceEqualityComparer.Instance)
            : context.Presentation.Slides;
        var fixedSlides = new JsonArray();
        int moved = 0;
        int skipped = 0;
        foreach (Slide slide in slides)
        {
            ReadingOrderPlan plan = ReadingOrder.Plan(slide, context.Scope.Cancellation);
            if (plan.MisorderedPercentBefore <= accepted || !ElementRef.TryOf(slide, out ElementRef? reference))
            {
                continue;
            }

            var movedRefs = new JsonArray();
            ElementRef[] changing = [.. plan.Moved().Select(static shape => ElementRef.TryOf(shape, out ElementRef? own) ? own : null).OfType<ElementRef>()];
            foreach (ElementRef shape in changing)
            {
                context.ReportChanging(shape);
                if (moved++ < AccessibilityTargets.MaxListed)
                {
                    movedRefs.Add((JsonNode)JsonValue.Create(shape.ToString()));
                }
            }

            plan.Apply();
            Array.ForEach(changing, context.ReportChanged);

            var skippedShapes = new JsonArray();
            foreach (IGrouping<Shape, BlockedShape> shape in plan.Blocked.GroupBy(static pair => pair.Shape))
            {
                if (skipped++ < AccessibilityTargets.MaxListed && ElementRef.TryOf(shape.Key, out ElementRef? own))
                {
                    skippedShapes.Add((JsonNode)new JsonObject
                    {
                        ["ref"] = own.ToString(),
                        ["reason"] = "overlaps",
                        ["with"] = new JsonArray([.. shape.Take(AccessibilityTargets.MaxListed).Select(static pair => (JsonNode)JsonValue.Create(ElementRef.Of(pair.Behind).ToString()))]),
                    });
                }
            }

            AccessibilityTargets.List(fixedSlides, new JsonObject
            {
                ["ref"] = reference.ToString(),
                ["moved"] = movedRefs,
                ["skipped"] = skippedShapes,
                ["misorderedPercent"] = Math.Round(plan.MisorderedPercentAfter, 2, MidpointRounding.AwayFromZero),
                ["clearsFinding"] = plan.MisorderedPercentAfter <= ReadingOrderRule.DefaultMaxMisorderedPercent,
            });
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["movedCount"] = moved, ["skippedCount"] = skipped, ["slides"] = fixedSlides }));
    }
}
