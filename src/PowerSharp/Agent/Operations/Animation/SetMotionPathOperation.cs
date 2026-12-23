// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

#pragma warning disable PSR003 // Percentages, fractions and degrees are written as the agent writes them (spec 20 section 12.3).
namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Sets the path of a motion effect, or adds an effect with a custom path to a shape (spec 20 section 12.3, FR-ANI-925).</summary>
public sealed record SetMotionPathOperation() : DeckOperation("setMotionPath")
{
    /// <summary>Gets the ref of a path effect.</summary>
    public string? Effect { get; init; }

    /// <summary>Gets the ref of a shape, which gets a new custom path effect.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the path: <c>{ preset, direction }</c> or <c>{ segments: [ { cmd, points } ] }</c>.</summary>
    public required JsonElement Path { get; init; }

    /// <summary>Gets the trigger of a new effect.</summary>
    public JsonElement? Trigger { get; init; }

    /// <summary>Gets <c>relative</c> or <c>fixed</c>.</summary>
    public string? EditMode { get; init; }

    /// <summary>Gets <c>parent</c> or <c>layout</c>.</summary>
    public string? Origin { get; init; }

    /// <summary>Gets whether the path runs backwards.</summary>
    public bool? Reverse { get; init; }

    /// <summary>Gets the rotation of the path about its start, in degrees.</summary>
    public double? RotateDegrees { get; init; }
}

internal static class SetMotionPathOperations
{
    private const int MaxSegments = 1000;
    private const double MaxCoordinate = 10;

    public static void Validate(SetMotionPathOperation operation, ValidationContext context)
    {
        if ((operation.Effect is null) == (operation.Target is null))
        {
            context.Report(PsaCodes.SchemaViolation, "/effect", "setMotionPath takes an effect or a target.", null, ["effect", "target"], null, "Give one of the two.");
            return;
        }

        if (operation.EditMode is { } mode && !TryEnum(mode, out MotionPathEditMode _))
        {
            context.Report(PsaCodes.SchemaViolation, "/editMode", "editMode is relative or fixed.", null, ["relative", "fixed"], mode);
        }

        if (operation.Origin is { } origin && !TryEnum(origin, out MotionOrigin _))
        {
            context.Report(PsaCodes.SchemaViolation, "/origin", "origin is parent or layout.", null, ["parent", "layout"], origin);
        }

        _ = PathOf(context, operation.Path);
        if (operation.Effect is { } reference)
        {
            if (TryEffect(context, reference, "/effect", out AnimationEffect? effect) && CheckEditable(context, effect.Sequence.Timing, "/effect")
                && !effect.Behaviors.OfType<AnimateMotionBehavior>().Any())
            {
                Report(context, TargetCannotTake, "/effect", "The effect moves nothing along a path.", null, reference);
            }

            return;
        }

        if (context.TryResolveTarget(operation.Target, "/target", out Shape? shape))
        {
            if (shape.FindAncestor<SlideBase>() is not Slide slide)
            {
                Report(context, TargetCannotTake, "/target", "The shape is not on a slide.", null, operation.Target);
            }
            else if (CheckEditable(context, slide.Timing, "/target"))
            {
                _ = Trigger(context, slide, operation.Trigger, "/trigger");
            }
        }
    }

    public static void Apply(SetMotionPathOperation operation, ApplyContext context)
    {
        var checks = new ValidationContext(context.Presentation, context.OperationIndex, context.Aliases, context.Resolver);
        MotionPath path = PathOf(checks, operation.Path)!;
        if (operation.Reverse == true)
        {
            path = path.Reverse();
        }

        if (operation.RotateDegrees is { } degrees && path.Segments.Count > 0 && path.Segments[0].Points.Count > 0)
        {
            path = MotionPathGeometry.Rotate(path, path.Segments[0].Points[0], Angle.FromDegrees(degrees));
        }

        AnimationEffect effect;
        bool created = operation.Effect is null;
        if (created)
        {
            Shape shape = context.ResolveTarget<Shape>(operation.Target!);
            var slide = (Slide)shape.FindAncestor<SlideBase>()!;
            TriggerChoice trigger = Trigger(checks, slide, operation.Trigger, "/trigger")!;
            // A preset path that is taken as it is keeps its preset, so that it is shown under its name; any other path is a custom one.
            EffectPreset? named = operation.Reverse != true && operation.RotateDegrees is null && PresetName(operation.Path) is { } name ? FindPreset(name) : null;
            EffectPreset preset = named ?? EffectPresets.FindByName("pathUser", EffectClass.MotionPath)!;
            effect = Sequence(slide.GetOrCreateTiming(), trigger).AddEffect(shape, preset.Key, trigger.Trigger, named is null ? new EffectOptions { Path = path } : null);
        }
        else
        {
            effect = (AnimationEffect)context.Resolver.Resolve(context.Presentation, ElementRef.Parse(operation.Effect!)).Node!;
        }

        foreach (AnimateMotionBehavior motion in effect.Behaviors.OfType<AnimateMotionBehavior>())
        {
            motion.Path = path;
            if (operation.EditMode is { } mode && TryEnum(mode, out MotionPathEditMode editMode))
            {
                motion.PathEditMode = editMode;
            }

            if (operation.Origin is { } origin && TryEnum(origin, out MotionOrigin motionOrigin))
            {
                motion.Origin = motionOrigin;
            }
        }

        if (created)
        {
            context.ReportCreated(RefOf(effect));
        }
        else
        {
            context.ReportChanged(RefOf(effect));
        }
    }

    private static MotionPath? PathOf(ValidationContext context, JsonElement value)
    {
        if (PresetName(value) is { } name)
        {
            if (FindPreset(name)?.Template?.Path is { } text)
            {
                return MotionPath.Parse(text);
            }

            Report(context, InvalidPath, "/path/preset", "No path preset has this name.", null, name, "line takes direction down, up, left or right; other names are the path presets of setAnimation.");
            return null;
        }

        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("segments", out JsonElement list) && list.ValueKind == JsonValueKind.Array
            && list.GetArrayLength() is > 0 and <= MaxSegments)
        {
            var segments = new List<MotionPathSegment>(list.GetArrayLength());
            foreach (JsonElement segment in list.EnumerateArray())
            {
                if (SegmentOf(segment) is not { } one || (segments.Count == 0 && one.Command != MotionPathCommand.MoveTo))
                {
                    Report(context, InvalidPath, "/path/segments/" + Say(segments.Count), "A segment is M, L, C or Z with its points, and a path starts with M.",
                        ["M with 1 point", "L with 1 point", "C with 3 points", "Z with none"], segment.GetRawText(), "Coordinates are slide fractions from -10 to 10.");
                    return null;
                }

                segments.Add(one);
            }

            return MotionPath.Create(segments);
        }

        Report(context, InvalidPath, "/path", "The path is { preset } or { segments } with 1 to 1000 segments.", ["{ preset, direction }", "{ segments }"]);
        return null;
    }

    /// <summary>The preset that <c>{ preset, direction }</c> names, or <c>null</c> for a path that is given by its segments.</summary>
    private static string? PresetName(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("preset", out JsonElement preset) || preset.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        string name = preset.GetString()!;
        return string.Equals(name, "line", StringComparison.OrdinalIgnoreCase)
            && value.TryGetProperty("direction", out JsonElement way) && way.ValueKind == JsonValueKind.String && way.GetString() is { Length: > 0 } direction
            ? "path" + char.ToUpperInvariant(direction[0]) + direction[1..]
            : name;
    }

    private static EffectPreset? FindPreset(string name)
    {
        return EffectPresets.FindByName(name, EffectClass.MotionPath) ?? EffectPresets.FindByName("path" + name, EffectClass.MotionPath);
    }

    private static MotionPathSegment? SegmentOf(JsonElement segment)
    {
        if (segment.ValueKind != JsonValueKind.Object || !segment.TryGetProperty("cmd", out JsonElement command) || command.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var points = new List<SlidePoint>(3);
        if (segment.TryGetProperty("points", out JsonElement list))
        {
            if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > 3)
            {
                return null;
            }

            foreach (JsonElement point in list.EnumerateArray())
            {
                if (point.ValueKind != JsonValueKind.Object || !point.TryGetProperty("x", out JsonElement x) || !point.TryGetProperty("y", out JsonElement y)
                    || x.ValueKind != JsonValueKind.Number || y.ValueKind != JsonValueKind.Number
                    || Math.Abs(x.GetDouble()) > MaxCoordinate || Math.Abs(y.GetDouble()) > MaxCoordinate)
                {
                    return null;
                }

                points.Add(new SlidePoint(x.GetDouble(), y.GetDouble()));
            }
        }

        return (command.GetString(), points.Count) switch
        {
            ("M", 1) => MotionPathSegment.MoveTo(points[0]),
            ("L", 1) => MotionPathSegment.LineTo(points[0]),
            ("C", 3) => MotionPathSegment.CurveTo(points[0], points[1], points[2]),
            ("Z", 0) => MotionPathSegment.Close(),
            _ => null,
        };
    }
}
