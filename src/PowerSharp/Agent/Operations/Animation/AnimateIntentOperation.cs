// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using PowerSharp.Animation;
using PowerSharp.Shapes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

#pragma warning disable PSR003 // Percentages, fractions and degrees are written as the agent writes them (spec 20 section 12.3).
namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Animates a slide by what is meant (spec 20 section 12.3, FR-ANI-940).</summary>
public sealed record AnimateIntentOperation() : DeckOperation("animateIntent")
{
    /// <summary>Gets the intent.</summary>
    public required string Intent { get; init; }

    /// <summary>Gets the slide or the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the preset used in place of the default.</summary>
    public string? Preset { get; init; }

    /// <summary>Gets the duration of each effect in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets <c>onClick</c> or <c>auto</c>.</summary>
    public string? Pacing { get; init; }

    /// <summary>Gets the pause of <c>auto</c> in milliseconds, 0 to 60000.</summary>
    public long? GapMs { get; init; }
}

internal static class AnimateIntentOperations
{
    public static void Validate(AnimateIntentOperation operation, ValidationContext context)
    {
        if (!TryEnum(operation.Intent, out AnimationIntent intent))
        {
            Report(context, UnknownIntent, "/intent", "No intent has this name.",
                [.. Array.ConvertAll(Enum.GetValues<AnimationIntent>(), static one => CamelCase(one))], operation.Intent);
            return;
        }

        if (operation.Pacing is not (null or "onClick" or "auto"))
        {
            context.Report(PsaCodes.SchemaViolation, "/pacing", "pacing is onClick or auto.", null, ["onClick", "auto"], operation.Pacing);
        }

        if (operation.DurationMs is < 10 or > 3_600_000)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/durationMs", "The duration is 10 to 3600000 milliseconds.", null, ["10 to 3600000"], null);
        }

        if (operation.GapMs is < 0 or > 60_000)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/gapMs", "The gap is 0 to 60000 milliseconds.", null, ["0 to 60000"], null);
        }

        if (!context.TryResolveTarget(operation.Target, "/target", out object? node))
        {
            return;
        }

        if (Parts(node) is not ({ } slide, var shape))
        {
            Report(context, TargetCannotTake, "/target", "The target is a slide or a shape of a slide.", ["slide", "shape"], node.GetType().Name);
            return;
        }

        IReadOnlyList<SetAnimationOperation>? expansion = AnimationIntents.TryExpand(slide, intent, shape, Options(operation), out string? problem);
        if (expansion is null)
        {
            Report(context, TargetCannotTake, "/target", problem!);
            return;
        }

        foreach (SetAnimationOperation one in expansion)
        {
            SetAnimationOperations.Validate(one, context);
        }
    }

    public static void Apply(AnimateIntentOperation operation, ApplyContext context)
    {
        _ = TryEnum(operation.Intent, out AnimationIntent intent);
        object node = context.ResolveTarget<object>(operation.Target);
        (Slide? slide, Shape? shape) = Parts(node)!.Value;
        IReadOnlyList<SetAnimationOperation> expansion = AnimationIntents.Expand(slide!, intent, shape, Options(operation));

        // The expansion is written before it is applied: a resolved sound would be lost otherwise.
        context.ReportData(DataOf(expansion));
        foreach (SetAnimationOperation one in expansion)
        {
            SetAnimationOperations.Apply(one, context);
        }
    }

    private static (Slide? Slide, Shape? Shape)? Parts(object node)
    {
        return node switch
        {
            Slide slide => (slide, null),
            Shape shape when shape.FindAncestor<SlideBase>() is Slide of => (of, shape),
            _ => null,
        };
    }

    private static AnimationIntentOptions Options(AnimateIntentOperation operation)
    {
        return new AnimationIntentOptions
        {
            Preset = operation.Preset,
            Duration = operation.DurationMs is { } duration ? TimeSpan.FromMilliseconds(duration) : null,
            IsAutomatic = operation.Pacing == "auto",
            Gap = TimeSpan.FromMilliseconds(operation.GapMs ?? 0),
        };
    }

    private static JsonElement DataOf(IReadOnlyList<SetAnimationOperation> expansion)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("intentTableVersion", AnimationIntents.TableVersion);
            writer.WriteStartArray("expansion");
            foreach (SetAnimationOperation one in expansion)
            {
                // The members of the operation after its name, so that each entry can be sent as it is.
                writer.WriteStartObject();
                writer.WriteString("op", "setAnimation");
                foreach (JsonProperty member in JsonSerializer.SerializeToElement(one, AnimationOperationJsonContext.Default.SetAnimationOperation).EnumerateObject())
                {
                    if (member.Name != "op")
                    {
                        member.WriteTo(writer);
                    }
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonElement.Parse(buffer.ToArray());
    }
}
