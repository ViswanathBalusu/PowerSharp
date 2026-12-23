// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Animation;

/// <summary>What changes the defaults of an intent.</summary>
public sealed record AnimationIntentOptions
{
    /// <summary>Gets the preset used in place of the one of the intent; it has to be of the class of the intent.</summary>
    public string? Preset { get; init; }

    /// <summary>Gets the duration of each effect.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>Gets whether what would wait for a click follows the effect before it.</summary>
    public bool IsAutomatic { get; init; }

    /// <summary>Gets the pause before an effect that follows another one by itself.</summary>
    public TimeSpan Gap { get; init; }
}

/// <summary>Turns an intent into <c>setAnimation</c> operations (spec 20 section 12.3, FR-ANI-940).</summary>
public static class AnimationIntents
{
    /// <summary>The version of the intent table.</summary>
    public static int TableVersion => 1;

    private const int MaxShapes = 500;

    /// <summary>Expands an intent on a slide without changing anything.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="intent">The intent.</param>
    /// <param name="target">The shape, or <see langword="null"/> for the default of the intent.</param>
    /// <param name="options">What changes the defaults.</param>
    /// <returns>The operations, in the order they apply.</returns>
    /// <exception cref="ArgumentException">The target does not fit the intent.</exception>
    public static IReadOnlyList<SetAnimationOperation> Expand(Slide slide, AnimationIntent intent, Shape? target = null, AnimationIntentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        return TryExpand(slide, intent, target, options ?? new AnimationIntentOptions(), out string? problem) is { } operations
            ? operations
            : throw new ArgumentException(problem, nameof(target));
    }

    /// <summary>Expands an intent and applies the operations in one atomic batch.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="intent">The intent.</param>
    /// <param name="target">The shape, or <see langword="null"/> for the default of the intent.</param>
    /// <param name="options">What changes the defaults.</param>
    /// <returns>The result of the batch.</returns>
    /// <exception cref="ArgumentException">The target does not fit the intent.</exception>
    public static ApplyResult Apply(Slide slide, AnimationIntent intent, Shape? target = null, AnimationIntentOptions? options = null)
    {
        IReadOnlyList<SetAnimationOperation> operations = Expand(slide, intent, target, options);
        return slide.Presentation!.Apply([.. operations]);
    }

    internal static IReadOnlyList<SetAnimationOperation>? TryExpand(Slide slide, AnimationIntent intent, Shape? target, AnimationIntentOptions options, out string? problem)
    {
        IntentRow row = IntentTable.Of(intent);
        string preset = options.Preset ?? row.Preset;
        if (EffectPresets.FindByName(preset, row.Class) is null)
        {
            problem = "The preset " + preset + " is not one of the class of the intent.";
            return null;
        }

        List<Shape> shapes = [.. slide.Shapes.Shapes.Take(MaxShapes)];
        long duration = options.Duration is { } given ? (long)given.TotalMilliseconds : row.DurationMs;
        SetAnimationOperation Make(Shape shape, string trigger)
        {
            if (trigger == "onClick" && options.IsAutomatic)
            {
                trigger = "afterPrevious";
            }

            return new SetAnimationOperation
            {
                Target = ElementRef.Of(shape).ToString(),
                Effect = new EffectValueJson(Text(preset)),
                Class = AnimationOperationSupport.ClassName(row.Class),
                Trigger = Text(trigger),
                DurationMs = duration,
                DelayMs = trigger == "afterPrevious" && options.IsAutomatic && options.Gap > TimeSpan.Zero ? (long)options.Gap.TotalMilliseconds : null,
            };
        }

        problem = null;
        Shape? chosen = target;
        switch (intent)
        {
            case AnimationIntent.RevealBulletsOneByOne or AnimationIntent.FocusThenDim:
                chosen ??= shapes.FirstOrDefault(static one => one.Placeholder?.Type is PlaceholderType.Body or PlaceholderType.Object && HasText(one));
                if (chosen is null || !HasText(chosen))
                {
                    problem = "The intent needs a shape with text: give one, or a slide with a body placeholder that has text.";
                    return null;
                }

                SetAnimationOperation reveal = Make(chosen, "onClick") with { TextBuild = "byLevel", Level = 1 };
                if (intent == AnimationIntent.FocusThenDim)
                {
                    reveal = reveal with { AfterAnimation = JsonSerializer.Deserialize("""{"kind":"dim","color":{"theme":"tx1","lumMod":0.5,"lumOff":0.5}}""", AnimationOperationJsonContext.Default.AfterAnimationJson) };
                }

                return [reveal];
            case AnimationIntent.BuildChartBySeries or AnimationIntent.BuildChartByCategory:
                chosen ??= Only<ChartFrame>(shapes);
                if (chosen is not ChartFrame chart)
                {
                    problem = "The intent needs a chart: give one, or a slide with exactly one.";
                    return null;
                }

                string type = chart.Chart.Type.ToString();
                if (options.Preset is null && !(type.Contains("Bar", StringComparison.Ordinal) || type.Contains("Column", StringComparison.Ordinal) || type.Contains("Area", StringComparison.Ordinal)))
                {
                    preset = "fade";
                }

                return [Make(chosen, "onClick") with { ChartBuild = intent == AnimationIntent.BuildChartBySeries ? "bySeries" : "byCategory", Subtype = preset == "wipe" ? "bottom" : null }];
            case AnimationIntent.EmphasizeShape:
                if (chosen is null)
                {
                    problem = "The intent needs a target.";
                    return null;
                }

                return [Make(chosen, "onClick")];
            case AnimationIntent.IntroduceTitle:
                chosen ??= shapes.FirstOrDefault(static one => one.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle);
                if (chosen is null)
                {
                    problem = "The slide has no title placeholder.";
                    return null;
                }

                return [Make(chosen, "withPrevious")];
            case AnimationIntent.SequenceSmartArtNodes:
                chosen ??= Only<SmartArtFrame>(shapes);
                if (chosen is not SmartArtFrame)
                {
                    problem = "The intent needs SmartArt: give one, or a slide with exactly one.";
                    return null;
                }

                return [Make(chosen, "onClick") with { SmartArtBuild = "oneByOne" }];
            default:
                List<Shape> visible = chosen is null ? [.. shapes.Where(static one => !one.IsHidden)] : [chosen];
                if (visible.Count == 0)
                {
                    problem = "The slide has no visible shape.";
                    return null;
                }

                return [.. visible.Select((one, index) => index == 0
                    ? Make(one, "withPrevious")
                    : Make(one, "afterPrevious") with { DelayMs = 100 })];
        }
    }

    private static Shape? Only<T>(List<Shape> shapes)
        where T : Shape
    {
        List<T> found = [.. shapes.OfType<T>().Take(2)];
        return found.Count == 1 ? found[0] : null;
    }

    private static bool HasText(Shape shape)
    {
        return shape is AutoShape { TextBody: { } body } && body.Paragraphs.Any(static paragraph => paragraph.Text.Length > 0);
    }

    private static JsonElement Text(string value)
    {
        return JsonElement.Parse("\"" + JsonEncodedText.Encode(value) + "\"");
    }
}
