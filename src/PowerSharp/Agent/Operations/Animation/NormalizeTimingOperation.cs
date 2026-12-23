// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Animation;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Brings the animation timing of a slide into the canonical form, which the typed API edits (spec 20 section 12.3, FR-ANI-928).</summary>
public sealed record NormalizeTimingOperation() : DeckOperation("normalizeTiming")
{
    /// <summary>Gets the ref of the slide.</summary>
    public required string Slide { get; init; }
}

internal static class NormalizeTimingOperations
{
    public static void Validate(NormalizeTimingOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Slide, "/slide", out Slide? _);
    }

    public static void Apply(NormalizeTimingOperation operation, ApplyContext context)
    {
        Slide slide = context.ResolveTarget<Slide>(operation.Slide);
        SlideTiming? timing = slide.Timing;
        bool wasReadOnly = timing?.IsReadOnly == true;
        bool normalized = timing?.Normalize() ?? true;
        context.ReportData(JsonElement.Parse(normalized ? """{"normalized":true}""" : """{"normalized":false}"""));
        if (wasReadOnly && normalized)
        {
            context.ReportChanged(ElementRef.Of(slide));
        }
    }
}
