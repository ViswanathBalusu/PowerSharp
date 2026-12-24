// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>What the target of <c>setAnimation</c> names, after its ref is resolved.</summary>
internal sealed record AnimationTargetChoice(Slide Slide, Shape Shape, Paragraph? Paragraph, SmartArtNode? Node, int? Series, int? Point);

/// <summary>Checks and applies <c>setAnimation</c>.</summary>
internal static class SetAnimationOperations
{
    public static void Validate(SetAnimationOperation operation, ValidationContext context)
    {
        AnimationTargetChoice? target = Target(context, operation.Target);
        if (target is null || !TryPreset(context, operation.Effect.Value, operation.Class, "/effect", out EffectPreset? preset, out int? number)
            || !TryKey(context, preset, operation.Subtype ?? operation.Direction, number, operation.Direction is null ? "/subtype" : "/direction", out EffectPresetKey key))
        {
            return;
        }

        if (!CheckEditable(context, target.Slide.Timing, "/target"))
        {
            return;
        }

        CheckBuilds(context, operation, target);
        CheckOptions(context, operation, preset.Template!, key);
        _ = Trigger(context, target.Slide, operation.Trigger, "/trigger");
        _ = CheckSound(context, operation.Sound, "/sound", loops: false, out _);
        if (operation.Position is { } position && !(position.ValueKind == JsonValueKind.String && position.GetString() == "end")
            && !(position.ValueKind == JsonValueKind.Number && position.TryGetInt32(out int index) && index >= 0))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/position", "The position is an index from 0 or end.", null, ["0", "end"], position.GetRawText());
        }

        if (operation.Repeat is { } repeat && RepeatOf(repeat) is null)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/repeat", "The repeat is a number from 0.001 to 9999 or a word.", null,
                ["0.001 to 9999", "untilNextClick", "untilEndOfSlide"], repeat.GetRawText());
        }

        if (operation.AfterAnimation is { } after)
        {
            bool dim = after.Kind == "dim";
            if (after.Kind is not ("none" or "dim" or "hideAfter" or "hideOnNextClick") || dim != (after.Color is not null))
            {
                context.Report(PsaCodes.SchemaViolation, "/afterAnimation", "afterAnimation is none, hideAfter, hideOnNextClick, or dim with a color.", null,
                    ["none", "dim", "hideAfter", "hideOnNextClick"], after.Kind);
            }
        }
    }

    public static void Apply(SetAnimationOperation operation, ApplyContext context)
    {
        AnimationTargetChoice target = Resolve(context.Resolver, context.Presentation, context.Aliases, context.OperationIndex, operation.Target)!;
        var checks = new ValidationContext(context.Presentation, context.OperationIndex, context.Aliases, context.Resolver);
        _ = TryPreset(checks, operation.Effect.Value, operation.Class, "/effect", out EffectPreset? preset, out int? number);
        _ = TryKey(checks, preset!, operation.Subtype ?? operation.Direction, number, "/subtype", out EffectPresetKey key);
        SlideTiming timing = target.Slide.GetOrCreateTiming();
        if (operation.Replace == true)
        {
            RemoveSameClass(context, timing, target, key.Class);
        }

        TriggerChoice trigger = Trigger(checks, target.Slide, operation.Trigger, "/trigger")!;
        AnimationSequence sequence = Sequence(timing, trigger);
        EffectOptions options = Options(operation);
        int? position = operation.Position is { ValueKind: JsonValueKind.Number } at ? at.GetInt32() : null;
        int before = sequence.Effects.Count;
        var added = new List<AnimationEffect>(Add(sequence, operation, target, key, trigger.Trigger, options));
        if (position is { } place && place < before)
        {
            for (int i = 0; i < added.Count; i++)
            {
                sequence.MoveEffect(added[i], place + i);
            }
        }

        foreach (AnimationEffect effect in added)
        {
            EffectTiming effectTiming = effect.Timing;
            if (operation.Repeat is { } repeat)
            {
                effectTiming.Repeat = RepeatOf(repeat)!.Value;
            }

            if (operation.AutoReverse is { } autoReverse)
            {
                effectTiming.AutoReverse = autoReverse;
            }

            if (operation.Rewind is { } rewind)
            {
                effectTiming.Rewind = rewind;
            }
        }

        foreach (AnimationEffect effect in added)
        {
            context.ReportCreated(RefOf(effect));
        }
    }

    internal static EffectRepeat? RepeatOf(JsonElement repeat)
    {
        return repeat.ValueKind switch
        {
            JsonValueKind.Number when repeat.GetDouble() is >= 0.001 and <= 9999 => EffectRepeat.Count(repeat.GetDouble()),
            JsonValueKind.String when repeat.GetString() == "untilNextClick" => EffectRepeat.UntilNextClick,
            JsonValueKind.String when repeat.GetString() == "untilEndOfSlide" => EffectRepeat.UntilEndOfSlide,
            _ => null,
        };
    }

    internal static TextIteration? IterationOf(string? unit, double? percent, long? milliseconds)
    {
        if (unit is null && percent is null && milliseconds is null)
        {
            return null;
        }

        _ = TryEnum(unit, out IterationUnit named);
        return milliseconds is { } time
            ? new TextIteration(named, backwards: false, TimeValue.FromMilliseconds((uint)time))
            : new TextIteration(named, backwards: false, percent is { } part ? Ratio.FromPercent(part) : TextIteration.DefaultIntervalFraction);
    }

    private static EffectOptions Options(SetAnimationOperation operation)
    {
        return new EffectOptions
        {
            Duration = operation.DurationMs is { } duration ? TimeSpan.FromMilliseconds(duration) : null,
            Delay = operation.DelayMs is { } delay ? TimeSpan.FromMilliseconds(delay) : null,
            Color = operation.Color?.Color,
            Amount = operation.Amount is { } amount ? Ratio.FromPercent(amount) : null,
            Angle = operation.AngleDegrees is { } degrees ? Angle.FromDegrees(degrees) : null,
            TextIteration = IterationOf(operation.TextUnit, operation.TextIntervalPercent, operation.TextIntervalMs),
            AfterAnimation = operation.AfterAnimation switch
            {
                null => null,
                { Kind: "dim" } dim => PowerSharp.Animation.AfterAnimation.Dim(dim.Color!.Color),
                { Kind: "hideAfter" } => PowerSharp.Animation.AfterAnimation.HideAfterAnimation,
                { Kind: "hideOnNextClick" } => PowerSharp.Animation.AfterAnimation.HideOnNextClick,
                _ => PowerSharp.Animation.AfterAnimation.None,
            },
            Sound = EffectSoundOf(operation.Sound),
        };
    }

    private static IReadOnlyList<AnimationEffect> Add(
        AnimationSequence sequence, SetAnimationOperation operation, AnimationTargetChoice target, EffectPresetKey key, EffectTrigger trigger, EffectOptions options)
    {
        if (target.Paragraph is { } paragraph)
        {
            return [sequence.AddEffect(paragraph, key, trigger, options)];
        }

        if (target.Node is { } node)
        {
            return [sequence.AddEffect(node, key, trigger, options)];
        }

        if (target.Shape is ChartFrame chart)
        {
            if (target.Series is { } series)
            {
                return
                [
                    target.Point is { } point
                        ? sequence.AddEffect(chart, ChartElementGrouping.PointInSeries, series, point, key, trigger, options)
                        : sequence.AddEffect(chart, ChartBuildGrouping.Series, series, key, trigger, options),
                ];
            }

            if (operation.ChartBuild is { } chartBuild && chartBuild != "asOne")
            {
                return sequence.AddEffects(chart, ChartBuildOf(chartBuild)!.Value, key, trigger, options);
            }
        }

        if (target.Shape is SmartArtFrame graphic && operation.SmartArtBuild is { } diagramBuild && diagramBuild != "asOne")
        {
            return sequence.AddEffects(graphic, DiagramBuildOf(diagramBuild)!.Value, key, trigger, options, operation.Reverse == true);
        }

        AnimationEffect effect = sequence.AddEffect(target.Shape, key, trigger, options);
        if (operation.TextBuild is not (null or "whole") && effect.TextBuild is { } build)
        {
            if (operation.TextBuild == "byLevel")
            {
                build.ShowByLevel(operation.Level ?? 1);
            }
            else
            {
                build.ShowAllParagraphsAtOnce();
            }

            if (operation.Reverse is { } reverse)
            {
                build.Reverse = reverse;
            }

            return build.Effects;
        }

        return [effect];
    }

    internal static ChartBuildKind? ChartBuildOf(string name)
    {
        return name switch
        {
            "bySeries" => ChartBuildKind.Series,
            "byCategory" => ChartBuildKind.Category,
            "bySeriesElement" => ChartBuildKind.SeriesElement,
            "byCategoryElement" => ChartBuildKind.CategoryElement,
            _ => null,
        };
    }

    internal static DiagramBuildKind? DiagramBuildOf(string name)
    {
        return name switch
        {
            "allAtOnce" => DiagramBuildKind.AllAtOnce,
            "oneByOne" => DiagramBuildKind.One,
            "levelOneByOne" => DiagramBuildKind.LevelOne,
            "levelAtOnce" => DiagramBuildKind.LevelAtOnce,
            _ => null,
        };
    }

    private static void RemoveSameClass(ApplyContext context, SlideTiming timing, AnimationTargetChoice target, EffectClass effectClass)
    {
        foreach (AnimationSequence sequence in timing.InteractiveSequences.Prepend<AnimationSequence>(timing.MainSequence).ToList())
        {
            IReadOnlyList<AnimationEffect> own = target.Paragraph is { } paragraph ? sequence.GetEffects(paragraph) : sequence.GetEffects(target.Shape);
            foreach (AnimationEffect effect in own.Where(one => one.Preset.Class == effectClass).Reverse().ToList())
            {
                context.ReportDeleted(RefOf(effect));
                sequence.RemoveEffect(effect);
            }
        }
    }

    private static void CheckBuilds(ValidationContext context, SetAnimationOperation operation, AnimationTargetChoice target)
    {
        bool hasText = target.Shape is AutoShape { TextBody: { } body } && body.Paragraphs.Count > 0;
        bool textAsked = operation.TextBuild is not null || operation.TextUnit is not null || operation.TextIntervalPercent is not null || operation.TextIntervalMs is not null;
        if (textAsked && !hasText)
        {
            Report(context, TargetCannotTake, operation.TextBuild is null ? "/textUnit" : "/textBuild", "The target has no text for a text build or unit.");
        }

        if (operation.TextBuild is not (null or "whole" or "allParagraphs" or "byLevel"))
        {
            context.Report(PsaCodes.SchemaViolation, "/textBuild", "textBuild is whole, allParagraphs or byLevel.", null, ["whole", "allParagraphs", "byLevel"], operation.TextBuild);
        }

        if (operation.ChartBuild is { } chart && (target.Shape is not ChartFrame || (chart != "asOne" && ChartBuildOf(chart) is null)))
        {
            Report(context, TargetCannotTake, "/chartBuild", "A chart build needs a chart as target.", ["asOne", "bySeries", "byCategory", "bySeriesElement", "byCategoryElement"], chart);
        }

        if (operation.SmartArtBuild is { } diagram && (target.Shape is not SmartArtFrame || (diagram != "asOne" && DiagramBuildOf(diagram) is null)))
        {
            Report(context, TargetCannotTake, "/smartArtBuild", "A SmartArt build needs SmartArt as target.", ["asOne", "allAtOnce", "oneByOne", "levelOneByOne", "levelAtOnce"], diagram);
        }
    }

    private static void CheckOptions(ValidationContext context, SetAnimationOperation operation, PresetTemplate template, EffectPresetKey key)
    {
        _ = key;
        if (operation.Color is not null && !template.HasColor)
        {
            context.Report(PsaCodes.SchemaViolation, "/color", "The preset takes no color.", null, null, "color");
        }

        if (operation.Amount is not null && !template.HasAmount)
        {
            context.Report(PsaCodes.SchemaViolation, "/amount", "The preset takes no amount.", null, null, "amount");
        }

        if (operation.AngleDegrees is not null && !template.HasAngle)
        {
            context.Report(PsaCodes.SchemaViolation, "/angleDegrees", "The preset takes no angle.", null, null, "angleDegrees");
        }
    }

    internal static AnimationTargetChoice? Target(ValidationContext context, string reference)
    {
        if (Resolve(context.Resolver, context.Presentation, context.Aliases, context.OperationIndex, reference) is { } choice)
        {
            return choice;
        }

        if (context.TryResolveTarget(reference, "/target", out object? node))
        {
            Report(context, TargetCannotTake, "/target", "The target cannot be animated.", ["shape", "paragraph", "chart series or point", "SmartArt node"], node.GetType().Name, target: reference);
        }

        return null;
    }

    // A series or point ref ends in chart/series:n[/point:m]; the chart is what the steps before name.
    internal static AnimationTargetChoice? Resolve(RefResolver resolver, Presentation presentation, BatchAliases aliases, int index, string reference)
    {
        if (Text.TextTargets.Parse(presentation, aliases, index, reference) is not { } parsed)
        {
            return null;
        }

        int? series = null;
        int? point = null;
        while (parsed.Steps.Count > 0 && parsed.Steps[^1].Kind is RefStepKind.Series or RefStepKind.Point or RefStepKind.Chart)
        {
            RefStep last = parsed.Steps[^1];
            if (last.Kind == RefStepKind.Series)
            {
                series = last.Index;
            }
            else if (last.Kind == RefStepKind.Point)
            {
                point = last.Index;
            }

            parsed = parsed.Parent!;
        }

        object? node = resolver.Resolve(presentation, parsed).Node;
        var paragraph = node as Paragraph;
        var diagramNode = node as SmartArtNode;
        var shape = node as Shape;
        for (ElementRef? up = parsed.Parent; shape is null && up is not null && (paragraph is not null || diagramNode is not null); up = up.Parent)
        {
            shape = resolver.Resolve(presentation, up).Node as Shape;
        }

        return shape?.FindAncestor<SlideBase>() is Slide slide ? new AnimationTargetChoice(slide, shape, paragraph, diagramNode, series, point) : null;
    }
}
