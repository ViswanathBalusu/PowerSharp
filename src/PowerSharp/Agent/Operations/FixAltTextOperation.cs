// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Nodes;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Accessibility;

/// <summary>
/// Marks shapes without alternative text as decorative where that is obvious (<c>fixAltText</c>, spec 40 FR-ENH-224): lines, small plain shapes and backgrounds. It never writes a description. The result
/// names the pictures and other shapes that need one; look at them and use <c>setAltText</c>, or let <c>GenerateAltTextAsync</c> of <c>PowerSharp.Ai</c> do it.
/// </summary>
public sealed record FixAltTextOperation() : DeckOperation("fixAltText")
{
    /// <summary>Gets the refs of slides or shapes, or <see langword="null"/> for every slide.</summary>
    public IReadOnlyList<string>? Targets { get; init; }
}

internal static class FixAltTextOperations
{
    public static void Validate(FixAltTextOperation operation, ValidationContext context)
    {
        AccessibilityTargets.Validate<ModelNode>(operation.Targets, context);
    }

    public static void Apply(FixAltTextOperation operation, ApplyContext context)
    {
        RefScopeSet? scope = AccessibilityTargets.Scope(operation.Targets, context);
        var decorative = new JsonArray();
        var needsAltText = new JsonArray();
        int decorativeCount = 0;
        int needsCount = 0;
        foreach ((Slide slide, _) in AccessibilityTargets.Slides(scope, context))
        {
            (IReadOnlyList<Shape> decoration, IReadOnlyList<Shape> needs) = DecorativeClassifier.Classify(slide);
            foreach (Shape shape in decoration)
            {
                if (ElementRef.TryOf(shape, out ElementRef? reference) && scope.Covers(reference))
                {
                    context.ReportChanging(reference);
                    shape.IsDecorative = true;
                    context.ReportChanged(reference);
                    decorativeCount++;
                    AccessibilityTargets.List(decorative, Entry(shape, reference));
                }
            }

            foreach (Shape shape in needs)
            {
                if (ElementRef.TryOf(shape, out ElementRef? reference) && scope.Covers(reference))
                {
                    needsCount++;
                    AccessibilityTargets.List(needsAltText, Entry(shape, reference));
                }
            }
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject
        {
            ["decorativeCount"] = decorativeCount,
            ["needsAltTextCount"] = needsCount,
            ["decorative"] = decorative,
            ["needsAltText"] = needsAltText,
        }));
    }

    private static JsonObject Entry(Shape shape, ElementRef reference)
    {
        return new JsonObject { ["ref"] = reference.ToString(), ["kind"] = DecorativeClassifier.KindOf(shape) };
    }
}
