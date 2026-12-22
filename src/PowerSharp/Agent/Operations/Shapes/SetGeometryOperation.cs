// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Changes the preset and the adjust values of a shape and keeps its frame, formatting and text (spec 09 section 12.3, FR-SHP-088, FR-SHP-420).</summary>
public sealed record SetGeometryOperation() : DeckOperation("setGeometry")
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the <c>ST_ShapeType</c> token of the preset, or <see langword="null"/> to keep the preset.</summary>
    public string? Preset { get; init; }

    /// <summary>Gets the adjust values to set, by name.</summary>
    public IReadOnlyDictionary<string, long>? Adjustments { get; init; }

    /// <summary>Gets a value indicating whether the adjust values go back to the defaults of the preset before <see cref="Adjustments"/> are set.</summary>
    public bool ResetAdjustments { get; init; }

    /// <summary>Gets a value indicating whether shape type and adjust handle locks are ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class SetGeometryOperations
{
    public static void Validate(SetGeometryOperation operation, ValidationContext context)
    {
        if (operation.Preset is null && (operation.Adjustments is null || operation.Adjustments.Count == 0) && !operation.ResetAdjustments)
        {
            context.Report(PsaCodes.SchemaViolation, "/preset", "setGeometry needs preset, adjustments or resetAdjustments.", null, ["preset", "adjustments", "resetAdjustments"], "none", "Give the preset to change to, or the adjust values to set.");
        }

        PresetShape preset = PresetShape.Unknown;
        if (operation.Preset is { } token && !PresetShapeTokens.TryParse(token, out preset))
        {
            var nearest = PresetCatalog.Suggest(token).Select(static entry => (entry.Token, entry.Name)).ToList();
            _ = ShapeOperationErrors.Report(context, "/preset", ShapeOperationErrors.UnknownPreset(token, nearest));
        }

        if (!context.TryResolveTarget(operation.Target, "/target", out Shape? shape))
        {
            return;
        }

        string target = ElementRef.Of(shape).ToString();
        if (!HasGeometry(shape))
        {
            ReportKind(context, shape, target);
            return;
        }

        var current = shape.CurrentGeometry as PresetGeometry;
        if (operation.Preset is null && current is null)
        {
            context.Report(PsaCodes.WrongTargetKind, "/target", "The shape has custom geometry, which has no preset adjust values.", target, ["a shape with preset geometry"], "custom geometry", "Give preset to replace the custom geometry.");
            return;
        }

        if (operation.Preset is not null)
        {
            if (preset == PresetShape.Unknown)
            {
                return;
            }

            if (current?.Preset != preset)
            {
                _ = ShapeTargets.CheckLock(context, shape, ShapeLockFlags.ChangeShapeType, "changeShapeType", operation.OverrideLocks, "/preset");
            }
        }
        else
        {
            preset = current!.Preset;
        }

        if (operation.Adjustments is { Count: > 0 } || operation.ResetAdjustments)
        {
            _ = ShapeTargets.CheckLock(context, shape, ShapeLockFlags.AdjustHandles, "adjustHandles", operation.OverrideLocks, "/adjustments");
        }

        if (operation.Adjustments is null || preset == PresetShape.Unknown)
        {
            return;
        }

        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        IReadOnlyList<AdjustmentInfo> infos = PresetGeometry.Create(preset).DescribeAdjustments(frame.Width, frame.Height);
        var ranges = infos.Select(static info => new AdjustmentRange(info.Name, info.DefaultValue, info.Minimum ?? -GeometryValue.MaxLiteralMagnitude, info.Maximum ?? GeometryValue.MaxLiteralMagnitude)).ToList();
        string name = PresetShapeTokens.ToToken(preset);
        foreach ((string key, long value) in operation.Adjustments.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            int index = ranges.FindIndex(range => string.Equals(range.Name, key, StringComparison.Ordinal));
            if (index < 0)
            {
                _ = ShapeOperationErrors.Report(context, "/adjustments", ShapeOperationErrors.UnknownAdjustment(key, name, ranges), target);
            }
            else if (value < ranges[index].Minimum || value > ranges[index].Maximum)
            {
                _ = ShapeOperationErrors.Report(context, "/adjustments/" + key, ShapeOperationErrors.AdjustmentOutOfRange(ranges[index], value, name), target);
            }
        }
    }

    public static void Apply(SetGeometryOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        var current = shape.CurrentGeometry as PresetGeometry;
        PresetShape preset = current?.Preset ?? PresetShape.Unknown;
        if (operation.Preset is { } token)
        {
            _ = PresetShapeTokens.TryParse(token, out preset);
        }

        PresetGeometry geometry = current is null || current.Preset != preset
            ? PresetGeometry.Create(preset)
            : operation.ResetAdjustments ? current.WithDefaultAdjustments() : current;
        if (operation.Adjustments is { } adjustments)
        {
            foreach ((string name, long value) in adjustments.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
            {
                geometry = geometry.WithAdjustment(name, value);
            }
        }

        if (geometry.Equals(shape.CurrentGeometry))
        {
            return;
        }

        var connectors = ConnectorChanges.Capture(context, [shape.Tree!], [shape]);
        shape.DeclaredGeometry = geometry;
        context.ReportChanged(ElementRef.Of(shape));
        connectors.Report(context);
    }

    public static bool HasGeometry(Shape shape)
    {
        return shape is AutoShape or Connector or PictureFrame;
    }

    public static void ReportKind(ValidationContext context, Shape shape, string target)
    {
        context.Report(
            PsaCodes.WrongTargetKind,
            "/target",
            "A shape of kind " + shape.Kind.ToString() + " has no geometry.",
            target,
            ["an auto shape, text box, connector or picture"],
            shape.Kind.ToString(),
            "Name an auto shape, a text box, a connector or a picture.");
    }
}
