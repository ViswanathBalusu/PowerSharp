// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Transitions;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>The slides and option families of the transition operations (spec 20 section 12.3, FR-ANI-927).</summary>
internal static class TransitionOperationSupport
{
    /// <summary>Reads <c>slides</c>: a list of slide refs or <c>all</c>.</summary>
    public static List<Slide>? Slides(ValidationContext context, JsonElement slides)
    {
        if (slides.ValueKind == JsonValueKind.String && slides.GetString() == "all")
        {
            return [.. context.Presentation.Slides];
        }

        if (slides.ValueKind != JsonValueKind.Array || slides.GetArrayLength() == 0)
        {
            context.Report(PsaCodes.SchemaViolation, "/slides", "slides is a list of slide refs or all.", null, ["all", "[ slide refs ]"], slides.ValueKind.ToString());
            return null;
        }

        var found = new List<Slide>();
        int index = 0;
        foreach (JsonElement one in slides.EnumerateArray())
        {
            string pointer = "/slides/" + Say(index++);
            if (context.TryResolveTarget(one.ValueKind == JsonValueKind.String ? one.GetString() : null, pointer, out Slide? slide))
            {
                found.Add(slide);
            }
        }

        return found.Count == index ? found : null;
    }

    public static List<Slide> Slides(ApplyContext context, JsonElement slides)
    {
        return slides.ValueKind == JsonValueKind.String
            ? [.. context.Presentation.Slides]
            : [.. slides.EnumerateArray().Select(one => context.ResolveTarget<Slide>(one.GetString()!))];
    }

    /// <summary>The options of a kind with the members of <c>options</c> over those it has; <see langword="null"/> when one does not fit (PSA2009).</summary>
    public static TransitionOptions? Options(ValidationContext context, TransitionKind kind, TransitionOptions current, JsonElement? options)
    {
        if (options is not { } value || value.ValueKind == JsonValueKind.Null)
        {
            return current;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            Report(context, InvalidTransitionOption, "/options", "options is an object.");
            return null;
        }

        foreach (JsonProperty member in value.EnumerateObject())
        {
            string? text = member.Value.ValueKind == JsonValueKind.String ? member.Value.GetString() : null;
            bool? flag = member.Value.ValueKind is JsonValueKind.True or JsonValueKind.False ? member.Value.GetBoolean() : null;
            int? number = member.Value.ValueKind == JsonValueKind.Number && member.Value.TryGetInt32(out int given) ? given : null;
            TransitionOptions? next = (current, member.Name) switch
            {
                (OrientationOptions o, "orientation") when TryEnum(text, out TransitionOrientation v) => o with { Orientation = v },
                (EightDirectionOptions o, "direction") when TryEnum(text, out EightDirection v) => o with { Direction = v },
                (SideDirectionOptions o, "direction") when TryEnum(text, out SideDirection v) => o with { Direction = v },
                (CornerDirectionOptions o, "direction") when TryEnum(text, out CornerDirection v) => o with { Direction = v },
                (LeftRightOptions o, "direction") when TryEnum(text, out LeftRightDirection v) => o with { Direction = v },
                (InOutOptions o, "direction") when TryEnum(text, out InOutDirection v) => o with { Direction = v },
                (SplitOptions o, "orientation") when TryEnum(text, out TransitionOrientation v) => o with { Orientation = v },
                (SplitOptions o, "direction") when TryEnum(text, out InOutDirection v) => o with { Direction = v },
                (ThroughBlackOptions o, "throughBlack") when flag is { } v => o with { ThroughBlack = v },
                (WheelOptions, "spokes") when number is >= 1 and <= WheelOptions.MaxSpokes => new WheelOptions(number.Value),
                (RevealOptions o, "direction") when TryEnum(text, out LeftRightDirection v) => o with { Direction = v },
                (RevealOptions o, "throughBlack") when flag is { } v => o with { ThroughBlack = v },
                (RippleOptions o, "direction") when TryEnum(text, out RippleOrigin v) => o with { Origin = v },
                (GlitterOptions o, "direction") when TryEnum(text, out SideDirection v) => o with { Direction = v },
                (GlitterOptions o, "pattern") when TryEnum(text, out GlitterPattern v) => o with { Pattern = v },
                (ShredOptions o, "direction") when TryEnum(text, out InOutDirection v) => o with { Direction = v },
                (ShredOptions o, "pattern") when TryEnum(text, out ShredPattern v) => o with { Pattern = v },
                (FlyThroughOptions o, "direction") when TryEnum(text, out InOutDirection v) => o with { Direction = v },
                (FlyThroughOptions o, "bounce") when flag is { } v => o with { Bounce = v },
                (PresetTransitionOptions o, "invertX") when flag is { } v => o with { InvertX = v },
                (PresetTransitionOptions o, "invertY") when flag is { } v => o with { InvertY = v },
                (MorphOptions o, "granularity") when TryEnum(text, out MorphGranularity v) => o with { Granularity = v },
                _ => null,
            };
            if (next is null)
            {
                string[] names = [.. AnimationViewBuilder.Options(current).Select(static one => one.Name)];
                Report(context, InvalidTransitionOption, "/options/" + member.Name, "The kind " + CamelCase(kind) + " has no such option or value.",
                    Expected(current, member.Name) ?? names, member.Value.GetRawText());
                return null;
            }

            current = next;
        }

        return current;
    }

    // The values of an enum option of the family, or null when the family has no option of the name.
    private static string[]? Expected(TransitionOptions current, string name)
    {
        foreach ((string option, object value) in AnimationViewBuilder.Options(current))
        {
            if (option == name)
            {
                return value switch
                {
                    bool => ["true", "false"],
                    int => ["1 to 32"],
                    _ => [.. Enum.GetNames(value.GetType()).Select(static one => char.ToLowerInvariant(one[0]) + one[1..])],
                };
            }
        }

        return null;
    }
}
