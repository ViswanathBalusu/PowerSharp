// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The enumerations that the schemas of the animation operations take from the preset catalog and the transition kinds when the schemas are
/// generated (spec 20 section 12.3, FR-ANI-930), with their examples.
/// </summary>
internal static class AnimationSchemaEnums
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        EffectPreset[] presets = [.. EffectPresets.All.Where(static preset => preset.Template is not null)];
        // Not an enum: names match without regard to case (FR-ANI-921), so they are listed in the description and the operation checks them.
        string names = string.Join(", ", presets.SelectMany(static preset => preset.Aliases.Prepend(preset.Name)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        string subtypes = Enum(presets.SelectMany(static preset => preset.Subtypes)
            .Where(static one => one.HasTemplate && one.Name != EffectSubtype.None)
            .Select(static one => AnimationOperationSupport.CamelCase(one.Name)));
        string kinds = Enum(System.Enum.GetValues<TransitionKind>().Where(static kind => kind != TransitionKind.Unknown).Select(static kind => AnimationOperationSupport.CamelCase(kind)));
        string intents = Enum(System.Enum.GetValues<AnimationIntent>().Select(static intent => AnimationOperationSupport.CamelCase(intent)));
        const string Slides = """{ "type": [ "string", "array" ], "minItems": 1, "description": "A list of slide refs, or all." }""";
        const string Repeat = """{ "type": [ "number", "string", "null" ], "minimum": 0.001, "maximum": 9999, "description": "A number of times, untilNextClick or untilEndOfSlide." }""";
        const string Delay = """{ "minimum": 0, "maximum": 86400000 }""";
        const string Duration = """{ "minimum": 10, "maximum": 3600000 }""";

        SchemaConstraint[] constraints =
        [
            Example(typeof(SetAnimationOperation), """{ "op": "setAnimation", "target": "slide:256/shape:4", "effect": "fade", "class": "entrance", "trigger": "afterPrevious", "durationMs": 500 }"""),
            new(typeof(SetAnimationOperation), "class", """{ "enum": [ "entrance", "exit", "emphasis", "path", "media", "verb", null ] }"""),
            new(typeof(SetAnimationOperation), "subtype", """{ "enum": """ + WithNull(subtypes) + " }"),
            new(typeof(SetAnimationOperation), "direction", """{ "enum": """ + WithNull(subtypes) + " }"),
            new(typeof(SetAnimationOperation), "repeat", Repeat),
            new(typeof(SetAnimationOperation), "delayMs", Delay),
            new(typeof(SetAnimationOperation), "durationMs", Duration),
            new(typeof(SetAnimationOperation), "level", """{ "minimum": 1, "maximum": 5 }"""),
            new(typeof(SetAnimationOperation), "textIntervalPercent", """{ "minimum": 0, "maximum": 100 }"""),
            new(typeof(SetAnimationOperation), "textIntervalMs", Delay),
            new(typeof(SetAnimationOperation), "amount", """{ "minimum": 0, "maximum": 10000 }"""),
            new(typeof(SetAnimationOperation), "angleDegrees", """{ "minimum": -3600, "maximum": 3600 }"""),
            Example(typeof(RemoveAnimationOperation), """{ "op": "removeAnimation", "target": "slide:256/timing/main/effect:0" }"""),
            Example(typeof(MoveAnimationOperation), """{ "op": "moveAnimation", "effect": "slide:256/timing/main/effect:2", "toIndex": 0 }"""),
            Example(typeof(ClearAnimationsOperation), """{ "op": "clearAnimations", "slide": "slide:256" }"""),
            Example(typeof(SetAnimationTimingOperation), """{ "op": "setAnimationTiming", "effect": "slide:256/timing/main/effect:0", "durationMs": 750 }"""),
            new(typeof(SetAnimationTimingOperation), "repeat", Repeat),
            new(typeof(SetAnimationTimingOperation), "delayMs", Delay),
            new(typeof(SetAnimationTimingOperation), "durationMs", Duration),
            new(typeof(SetAnimationTimingOperation), "speedPercent", """{ "minimum": 1, "maximum": 1000 }"""),
            new(typeof(SetAnimationTimingOperation), "accelerate", """{ "minimum": 0, "maximum": 1 }"""),
            new(typeof(SetAnimationTimingOperation), "decelerate", """{ "minimum": 0, "maximum": 1 }"""),
            Example(typeof(SetTextBuildOperation), """{ "op": "setTextBuild", "effect": "slide:256/timing/main/effect:0", "build": "byLevel", "level": 1 }"""),
            new(typeof(SetTextBuildOperation), "level", """{ "minimum": 1, "maximum": 5 }"""),
            new(typeof(SetTextBuildOperation), "textIntervalPercent", """{ "minimum": 0, "maximum": 100 }"""),
            new(typeof(SetTextBuildOperation), "textIntervalMs", Delay),
            Example(typeof(SetMotionPathOperation), """{ "op": "setMotionPath", "target": "slide:256/shape:4", "path": { "segments": [ { "cmd": "M", "points": [ { "x": 0, "y": 0 } ] }, { "cmd": "L", "points": [ { "x": 0.25, "y": 0 } ] } ] } }"""),
            Example(typeof(SetEffectBehaviorsOperation), """{ "op": "setEffectBehaviors", "effect": "slide:256/timing/main/effect:0", "behaviors": [ { "kind": "set", "attributes": [ "style.visibility" ], "to": "visible", "durationMs": 1 } ] }"""),
            Example(typeof(NormalizeTimingOperation), """{ "op": "normalizeTiming", "slide": "slide:256" }"""),
            Example(typeof(SetTransitionOperation), """{ "op": "setTransition", "slides": "all", "kind": "push", "options": { "direction": "left" }, "durationMs": 700 }"""),
            new(typeof(SetTransitionOperation), "slides", Slides),
            new(typeof(SetTransitionOperation), "kind", """{ "enum": """ + WithNull(kinds) + " }"),
            new(typeof(SetTransitionOperation), "durationMs", """{ "minimum": 0, "maximum": 59990 }"""),
            new(typeof(SetTransitionOperation), "advanceAfterMs", """{ "type": [ "integer", "null" ], "minimum": 0, "maximum": 86399990 }"""),
            Example(typeof(RemoveTransitionOperation), """{ "op": "removeTransition", "slides": [ "slide:256" ] }"""),
            new(typeof(RemoveTransitionOperation), "slides", Slides),
            Example(typeof(ApplyTransitionToAllOperation), """{ "op": "applyTransitionToAll", "from": "slide:256" }"""),
            Example(typeof(AnimateIntentOperation), """{ "op": "animateIntent", "intent": "revealBulletsOneByOne", "target": "slide:257" }"""),
            new(typeof(AnimateIntentOperation), "intent", """{ "enum": """ + intents + " }"),
            new(typeof(AnimateIntentOperation), "durationMs", Duration),
            new(typeof(AnimateIntentOperation), "gapMs", """{ "minimum": 0, "maximum": 60000 }"""),
        ];
        SharedSchemaDefinition[] definitions =
        [
            new(
                "animationEffect",
                typeof(EffectValueJson),
                """{ "description": "A preset name or alias, without regard to case, or a preset by class and number. Names: """ + names + """.", "anyOf": [ { "type": "string" }, { "type": "object", "additionalProperties": false, "required": [ "class", "presetId" ], "properties": { "class": { "type": "string" }, "presetId": { "type": "integer" }, "subtype": { "type": "integer" } } } ] }"""),
            new(
                "transitionOptions",
                typeof(TransitionOptionsJson),
                """{ "description": "The options of the family of the kind.", "type": "object", "additionalProperties": false, "properties": { "orientation": { "type": "string" }, "direction": { "type": "string" }, "throughBlack": { "type": "boolean" }, "spokes": { "type": "integer", "minimum": 1, "maximum": 32 }, "pattern": { "type": "string" }, "bounce": { "type": "boolean" }, "invertX": { "type": "boolean" }, "invertY": { "type": "boolean" }, "granularity": { "type": "string" } } }"""),
        ];
        return core.Combine(SchemaConstraints.Create(definitions, constraints));
    }

    private static SchemaConstraint Example(Type type, string example)
    {
        return new SchemaConstraint(type, null, """{ "examples": [ """ + example + " ] }");
    }

    private static string Enum(IEnumerable<string> values)
    {
        return "[ " + string.Join(", ", values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(static value => "\"" + JsonEncodedText.Encode(value) + "\"")) + " ]";
    }

    private static string WithNull(string array)
    {
        return array[..^2] + ", null ]";
    }
}
