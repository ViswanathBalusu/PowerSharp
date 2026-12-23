// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>The <c>ungroup</c> operation: the children of a group take its place, where they are on the slide (spec 09 section 12, FR-SHP-418).</summary>
public sealed record UngroupOperation() : DeckOperation("ungroup")
{
    /// <summary>Gets the ref of the group.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether the ungrouping lock of the group is ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class UngroupOperations
{
    public static void Validate(UngroupOperation operation, ValidationContext context)
    {
        if (!context.TryResolveTarget(operation.Target, "/target", out Shape? shape))
        {
            return;
        }

        if (shape is not GroupShape)
        {
            context.Report(PsaCodes.WrongTargetKind, "/target", "Only a group can be ungrouped.", ElementRef.Of(shape).ToString(), ["a group"], shape.Kind.ToString(), "Give the ref of a group shape.");
            return;
        }

        _ = ShapeTargets.CheckLock(context, shape, ShapeLockFlags.Ungrouping, "ungrouping", operation.OverrideLocks, "/target");
    }

    public static void Apply(UngroupOperation operation, ApplyContext context)
    {
        GroupShape group = context.ResolveTarget<GroupShape>(operation.Target);
        ShapeTree tree = group.Tree!;
        var reference = ElementRef.Of(group);

        var dropped = new List<string>();
        if (group.FormatOrNull is { } format)
        {
            if (format.Fill is not null)
            {
                dropped.Add("fill");
            }

            if (format.Effects is not null)
            {
                dropped.Add("effects");
            }

            if (format.Scene3D is not null)
            {
                dropped.Add("3D scene");
            }
        }

        context.ReportChanging(reference);
        var connectors = ConnectorChanges.Capture(context, [tree], [group]);
        IReadOnlyList<Shape> children = tree.Ungroup(group);
        context.ReportDeleted(reference);
        foreach (Shape child in children)
        {
            context.ReportChanged(ElementRef.Of(child));
        }

        connectors.Report(context);
        if (dropped.Count > 0)
        {
            ShapeOperationErrors.Report(context, "/target", ShapeOperationErrors.UngroupDropped(dropped), reference.ToString());
        }
    }
}
