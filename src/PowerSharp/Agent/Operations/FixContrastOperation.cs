// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Accessibility;

/// <summary>
/// Finds text with less contrast than WCAG 2.2 AA asks for and the nearest color of the theme that has enough on what is behind the text (<c>fixContrast</c>, spec 40 FR-ENH-223). It proposes the colors,
/// and gives them to the text when <see cref="Apply"/> is set. It needs the layout services of <c>PowerSharp.Rendering</c>.
/// </summary>
public sealed record FixContrastOperation() : DeckOperation("fixContrast")
{
    /// <summary>Gets the refs of slides or elements, or <see langword="null"/> for every slide.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets a value indicating whether the text gets the proposed colors.</summary>
    public bool Apply { get; init; }
}

internal static class FixContrastOperations
{
    public static void Validate(FixContrastOperation operation, ValidationContext context)
    {
        if (context.Layout.TextFit is not IContrastProposer)
        {
            context.Report(
                "PSA2401",
                string.Empty,
                "fixContrast needs the layout services of the package PowerSharp.Rendering.",
                hint: "Reference PowerSharp.Rendering and set ApplyOptions.Layout to RenderingLayoutServices.Default.");
        }

        AccessibilityTargets.Validate<ModelNode>(operation.Targets, context);
    }

    public static void Apply(FixContrastOperation operation, ApplyContext context)
    {
        var proposer = (IContrastProposer)context.Layout.TextFit!;
        RefScopeSet? scope = AccessibilityTargets.Scope(operation.Targets, context);
        var proposals = new JsonArray();
        var undecided = new JsonArray();
        int proposedCount = 0;
        int undecidedCount = 0;
        foreach ((Slide slide, ElementRef slideRef) in AccessibilityTargets.Slides(scope, context))
        {
            if (proposer.Propose(slide, scope, context.Scope.Cancellation) is not { } found)
            {
                undecidedCount++;
                AccessibilityTargets.List(undecided, new JsonObject { ["ref"] = slideRef.ToString(), ["reason"] = "notMeasured" });
                continue;
            }

            foreach (ContrastProposal proposal in found)
            {
                string reference = proposal.Ref.ToString();
                var entry = new JsonObject { ["ref"] = reference, ["ratio"] = Round(proposal.Ratio), ["required"] = proposal.Required };
                if (proposal.Color is not { } color)
                {
                    entry["reason"] = "noColor";
                    undecidedCount++;
                    AccessibilityTargets.List(undecided, entry);
                    continue;
                }

                var value = ColorValueJson.FromColor(color);
                entry["color"] = ToNode(color);
                entry["newRatio"] = Round(proposal.NewRatio);
                if (operation.Apply && IsLocked(context, reference))
                {
                    entry["reason"] = "locked";
                    undecidedCount++;
                    AccessibilityTargets.List(undecided, entry);
                    continue;
                }

                if (operation.Apply)
                {
                    // Runs are not merged here: the refs of the other proposals have to stay right.
                    context.ReportChanging(proposal.Ref);
                    FormatTextOperations.Apply(new FormatTextOperation { Target = reference, Normalize = false, Format = new RunFormatJson { Color = value } }, context);
                }

                proposedCount++;
                AccessibilityTargets.List(proposals, entry);
            }
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject
        {
            ["applied"] = operation.Apply,
            ["proposedCount"] = proposedCount,
            ["undecidedCount"] = undecidedCount,
            ["proposals"] = proposals,
            ["undecided"] = undecided,
        }));
    }

    private static JsonNode ToNode(ColorSpec color)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            ColorLiteralJson.Write(writer, color);
        }

        return JsonNode.Parse(buffer.WrittenSpan)!;
    }

    private static bool IsLocked(ApplyContext context, string reference)
    {
        return TextTargets.ShapeOf(TextTargets.Text(context, reference).Body) is { } shape && (shape.Locks & ShapeLockFlags.EditText) != 0;
    }

    // Down, so that a ratio that is too small never looks like enough.
    private static double Round(double ratio)
    {
        return Math.Round(ratio, 2, MidpointRounding.ToZero);
    }
}
