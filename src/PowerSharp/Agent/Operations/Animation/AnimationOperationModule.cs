// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>The operations of animations and transitions (spec 20 section 12.3).</summary>
internal sealed class AnimationOperationModule : IOperationModule
{
    private AnimationOperationModule()
    {
    }

    internal static AnimationOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new AnimationOperationModule());

    public string Name => "PowerSharp.Animation";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<SetAnimationOperation>(
            "setAnimation", "Animation", OperationFlags.None, AnimationOperationJsonContext.Default.SetAnimationOperation,
            static () => Schema("setAnimation"), SetAnimationOperations.Validate, SetAnimationOperations.Apply),
        new OperationDescriptor<RemoveAnimationOperation>(
            "removeAnimation", "Animation", OperationFlags.Destructive, AnimationOperationJsonContext.Default.RemoveAnimationOperation,
            static () => Schema("removeAnimation"), RemoveAnimationOperations.Validate, RemoveAnimationOperations.Apply),
        new OperationDescriptor<MoveAnimationOperation>(
            "moveAnimation", "Animation", OperationFlags.None, AnimationOperationJsonContext.Default.MoveAnimationOperation,
            static () => Schema("moveAnimation"), MoveAnimationOperations.Validate, MoveAnimationOperations.Apply),
        new OperationDescriptor<ClearAnimationsOperation>(
            "clearAnimations", "Animation", OperationFlags.Destructive | OperationFlags.Idempotent, AnimationOperationJsonContext.Default.ClearAnimationsOperation,
            static () => Schema("clearAnimations"), ClearAnimationsOperations.Validate, ClearAnimationsOperations.Apply),
        new OperationDescriptor<SetAnimationTimingOperation>(
            "setAnimationTiming", "Animation", OperationFlags.Idempotent, AnimationOperationJsonContext.Default.SetAnimationTimingOperation,
            static () => Schema("setAnimationTiming"), SetAnimationTimingOperations.Validate, SetAnimationTimingOperations.Apply),
        new OperationDescriptor<SetTextBuildOperation>(
            "setTextBuild", "Animation", OperationFlags.None, AnimationOperationJsonContext.Default.SetTextBuildOperation,
            static () => Schema("setTextBuild"), SetTextBuildOperations.Validate, SetTextBuildOperations.Apply),
        new OperationDescriptor<SetMotionPathOperation>(
            "setMotionPath", "Animation", OperationFlags.None, AnimationOperationJsonContext.Default.SetMotionPathOperation,
            static () => Schema("setMotionPath"), SetMotionPathOperations.Validate, SetMotionPathOperations.Apply),
        new OperationDescriptor<SetEffectBehaviorsOperation>(
            "setEffectBehaviors", "Animation", OperationFlags.Idempotent, AnimationOperationJsonContext.Default.SetEffectBehaviorsOperation,
            static () => Schema("setEffectBehaviors"), SetEffectBehaviorsOperations.Validate, SetEffectBehaviorsOperations.Apply),
        new OperationDescriptor<NormalizeTimingOperation>(
            "normalizeTiming", "Animation", OperationFlags.Idempotent, AnimationOperationJsonContext.Default.NormalizeTimingOperation,
            static () => Schema("normalizeTiming"), NormalizeTimingOperations.Validate, NormalizeTimingOperations.Apply),
        new OperationDescriptor<SetTransitionOperation>(
            "setTransition", "Slides", OperationFlags.Idempotent, AnimationOperationJsonContext.Default.SetTransitionOperation,
            static () => Schema("setTransition"), SetTransitionOperations.Validate, SetTransitionOperations.Apply),
        new OperationDescriptor<RemoveTransitionOperation>(
            "removeTransition", "Slides", OperationFlags.Destructive | OperationFlags.Idempotent, AnimationOperationJsonContext.Default.RemoveTransitionOperation,
            static () => Schema("removeTransition"), RemoveTransitionOperations.Validate, RemoveTransitionOperations.Apply),
        new OperationDescriptor<ApplyTransitionToAllOperation>(
            "applyTransitionToAll", "Slides", OperationFlags.Idempotent, AnimationOperationJsonContext.Default.ApplyTransitionToAllOperation,
            static () => Schema("applyTransitionToAll"), ApplyTransitionToAllOperations.Validate, ApplyTransitionToAllOperations.Apply),
        new OperationDescriptor<AnimateIntentOperation>(
            "animateIntent", "Animation", OperationFlags.None, AnimationOperationJsonContext.Default.AnimateIntentOperation,
            static () => Schema("animateIntent"), AnimateIntentOperations.Validate, AnimateIntentOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SetAnimationOperation))]
[JsonSerializable(typeof(RemoveAnimationOperation))]
[JsonSerializable(typeof(MoveAnimationOperation))]
[JsonSerializable(typeof(ClearAnimationsOperation))]
[JsonSerializable(typeof(SetAnimationTimingOperation))]
[JsonSerializable(typeof(SetTextBuildOperation))]
[JsonSerializable(typeof(SetMotionPathOperation))]
[JsonSerializable(typeof(SetEffectBehaviorsOperation))]
[JsonSerializable(typeof(NormalizeTimingOperation))]
[JsonSerializable(typeof(SetTransitionOperation))]
[JsonSerializable(typeof(RemoveTransitionOperation))]
[JsonSerializable(typeof(ApplyTransitionToAllOperation))]
[JsonSerializable(typeof(AnimateIntentOperation))]
internal sealed partial class AnimationOperationJsonContext : JsonSerializerContext;
