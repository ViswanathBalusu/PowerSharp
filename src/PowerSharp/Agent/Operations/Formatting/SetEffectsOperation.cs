// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>Changes the effects of auto shapes, connectors, pictures and groups (spec 10 section 12.4, FR-FMT-412).</summary>
public sealed record SetEffectsOperation() : DeckOperation("setEffects")
{
    /// <summary>Gets the refs of the shapes.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the effects.</summary>
    public required EffectsSpecJson Effects { get; init; }

    /// <summary>Gets whether effects that are not named keep their declared values; <see langword="true"/> when left out.</summary>
    public bool? Merge { get; init; }
}

internal static class SetEffectsOperations
{
    private static readonly ConditionalWeakTable<SetEffectsOperation, EffectsRequest> s_parsed = [];

    public static void Validate(SetEffectsOperation operation, ValidationContext context)
    {
        var request = EffectsRequest.Parse(new SpecReader(context), operation.Effects.Value, "/effects");
        var targets = new List<(Shape Shape, string Pointer, string Ref)>();
        _ = FormattingOperationErrors.TryTargets(context, operation.Targets, targets);
        foreach ((Shape shape, string pointer, string target) in targets)
        {
            if (!FormattingOperationErrors.IsFormattable(shape))
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "effects", "Effects go with auto shapes, connectors, pictures and groups.");
            }
            else if (request is { Inherit: false, None: false } && operation.Merge != false && Declared(shape) is EffectDag)
            {
                context.Report(
                    "PSA1009", pointer, PsaCodes.Format("PSA1009", "The shape has an effect graph, which cannot be edited effect by effect."), target,
                    ["merge false", "effects none or inherit"], "effectDag", "Set merge to false to replace the graph, or remove it with \"none\" or \"inherit\".");
            }
        }

        if (request is not null)
        {
            s_parsed.AddOrUpdate(operation, request);
        }
    }

    public static void Apply(SetEffectsOperation operation, ApplyContext context)
    {
        EffectsRequest request = s_parsed.TryGetValue(operation, out EffectsRequest? parsed) ? parsed : throw new System.InvalidOperationException("The effects were not parsed.");
        foreach (string target in operation.Targets)
        {
            Shape shape = context.ResolveTarget<Shape>(target);
            var reference = ElementRef.Of(shape);
            context.ReportChanging(reference);
            EffectProperties? effects = request.Apply(
                Declared(shape), () => shape.GetEffectiveFormat().Effects.Value as EffectList ?? EffectList.Empty, operation.Merge != false);
            if (shape is GroupShape group)
            {
                group.Format.Effects = effects;
            }
            else
            {
                FormattingOperationErrors.FormatOf(shape)!.Effects = effects;
            }

            context.ReportChanged(reference);
        }
    }

    private static EffectProperties? Declared(Shape shape)
    {
        return shape is GroupShape group ? group.Format.Effects : FormattingOperationErrors.FormatOf(shape)?.Effects;
    }
}
