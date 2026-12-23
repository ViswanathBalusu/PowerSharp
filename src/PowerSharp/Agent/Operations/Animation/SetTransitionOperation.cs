// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.Transitions;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

#pragma warning disable PSR003 // Percentages, fractions and degrees are written as the agent writes them (spec 20 section 12.3).
namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Sets the transition of slides (spec 20 section 12.3, FR-ANI-927). What is not given stays.</summary>
public sealed record SetTransitionOperation() : DeckOperation("setTransition")
{
    /// <summary>Gets the slides: a list of refs or <c>all</c>.</summary>
    public required JsonElement Slides { get; init; }

    /// <summary>Gets the kind.</summary>
    public string? Kind { get; init; }

    /// <summary>Gets the options of the family of the kind.</summary>
    public TransitionOptionsJson? Options { get; init; }

    /// <summary>Gets <c>slow</c>, <c>medium</c> or <c>fast</c>.</summary>
    public string? Speed { get; init; }

    /// <summary>Gets the duration in milliseconds, 0 to 59990.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets whether a click advances the slide.</summary>
    public bool? AdvanceOnClick { get; init; }

    /// <summary>Gets the time after which the slide advances in milliseconds; <c>null</c> removes it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    [AcceptsNull]
    public JsonElement AdvanceAfterMs { get; init; }

    /// <summary>Gets the sound.</summary>
    public AnimationSoundJson? Sound { get; init; }
}

internal static class SetTransitionOperations
{
    private const long MaxDurationMs = 59_990;
    private const long MaxAdvanceMs = 86_399_990;

    public static void Validate(SetTransitionOperation operation, ValidationContext context)
    {
        System.Collections.Generic.List<Slide>? slides = TransitionOperationSupport.Slides(context, operation.Slides);
        TransitionKind kind = default;
        if (operation.Kind is { } name && (!TryEnum(name, out kind) || kind == TransitionKind.Unknown))
        {
            Report(context, UnknownTransition, "/kind", "No transition has this name.", null, name, "The kinds are in the schema of setTransition.");
            return;
        }

        if (operation.Speed is { } speed && !TryEnum(speed, out TransitionSpeed _))
        {
            context.Report(PsaCodes.SchemaViolation, "/speed", "speed is slow, medium or fast.", null, ["slow", "medium", "fast"], speed);
        }

        if (operation.DurationMs is < 0 or > MaxDurationMs)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/durationMs", "The duration of a transition is up to 59990 milliseconds.", null, ["0 to 59990"], null);
        }

        JsonElement after = operation.AdvanceAfterMs;
        if (after.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null)
            && !(after.ValueKind == JsonValueKind.Number && after.TryGetInt64(out long time) && time is >= 0 and <= MaxAdvanceMs))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/advanceAfterMs", "advanceAfterMs is up to 86399990 milliseconds or null.", null, ["0 to 86399990", "null"], after.GetRawText());
        }

        if (operation.Sound?.None != true)
        {
            _ = CheckSound(context, operation.Sound, "/sound", loops: true, out _);
        }

        if (operation.Options is null || slides is null)
        {
            return;
        }

        foreach (Slide slide in slides)
        {
            TransitionKind of = operation.Kind is null ? slide.Transition?.Kind ?? TransitionKind.None : kind;
            TransitionOptions current = operation.Kind is null && slide.Transition is { } own ? own.Options : TransitionFamilies.DefaultOf(of);
            if (TransitionOperationSupport.Options(context, of, current, operation.Options.Value) is null)
            {
                return;
            }
        }
    }

    public static void Apply(SetTransitionOperation operation, ApplyContext context)
    {
        var checks = new ValidationContext(context.Presentation, context.OperationIndex, context.Aliases, context.Resolver);
        foreach (Slide slide in TransitionOperationSupport.Slides(context, operation.Slides))
        {
            bool had = slide.Transition is not null;
            SlideTransition transition = slide.GetOrCreateTransition();
            if (operation.Kind is { } name && TryEnum(name, out TransitionKind kind))
            {
                TransitionOptions start = kind == transition.Kind ? transition.Options : TransitionFamilies.DefaultOf(kind);
                transition.Set(kind, TransitionOperationSupport.Options(checks, kind, start, operation.Options?.Value));
            }
            else if (operation.Options is not null)
            {
                transition.Set(transition.Kind, TransitionOperationSupport.Options(checks, transition.Kind, transition.Options, operation.Options.Value));
            }

            if (operation.Speed is { } speed && TryEnum(speed, out TransitionSpeed named))
            {
                transition.Speed = named;
            }

            if (operation.DurationMs is { } duration)
            {
                transition.Duration = TimeSpan.FromMilliseconds(duration);
            }

            if (operation.AdvanceOnClick is { } click)
            {
                transition.AdvanceOnClick = click;
            }

            if (operation.AdvanceAfterMs.ValueKind != JsonValueKind.Undefined)
            {
                transition.AdvanceAfter = operation.AdvanceAfterMs.ValueKind == JsonValueKind.Null ? null : TimeSpan.FromMilliseconds(operation.AdvanceAfterMs.GetInt64());
            }

            if (operation.Sound is { } sound)
            {
                transition.Sound = sound switch
                {
                    { None: true } => null,
                    { StopPrevious: true } => new StopPreviousSound(),
                    _ => new StartTransitionSound(MediaSources.Take(sound.Source!).Blob, sound.Name ?? "sound", Loop: sound.Loop == true),
                };
            }

            ElementRef reference = ElementRef.Of(slide).Append(RefStep.Create(RefStepKind.Transition));
            if (had)
            {
                context.ReportChanged(reference);
            }
            else
            {
                context.ReportCreated(reference);
            }
        }
    }
}
