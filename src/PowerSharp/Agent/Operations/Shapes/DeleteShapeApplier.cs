// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Deletes shapes with everything that depends on them (spec 09 section 12.3, FR-SHP-255, FR-SHP-412).</summary>
public sealed record DeleteElementOperation() : DeckOperation("deleteElement")
{
    /// <summary>Gets the refs of the shapes to delete; they need not have the same parent.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets a value indicating whether select locks of the shapes are ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class DeleteShapeApplier
{
    public static void Validate(DeleteElementOperation operation, ValidationContext context)
    {
        if (operation.Targets.Count == 0)
        {
            context.Report(PsaCodes.SchemaViolation, "/targets", "targets is empty; list the refs of one or more shapes.", null, ["one or more shape refs"], "none", "Give targets as a list of shape refs such as slide:257/shape:4.");
            return;
        }

        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < operation.Targets.Count; i++)
        {
            string pointer = "/targets/" + i.ToString(CultureInfo.InvariantCulture);
            if (!context.TryResolveTarget(operation.Targets[i], pointer, out object? node))
            {
                continue;
            }

            if (!seen.Add(node))
            {
                context.Report(PsaCodes.ValueOutOfRange, pointer, "The element is listed twice in targets.", ElementRef.Of(node).ToString(), ["distinct elements"], null, "List each element once.");
                continue;
            }

            // Controls and zoom items are no shapes; another kind of node is reported as the wrong one.
            if (DeleteObjectApplier.Handles(node) || (node is not Shape && !context.TryResolveTarget(operation.Targets[i], pointer, out Shape? _)))
            {
                continue;
            }

            var shape = (Shape)node;

            _ = ShapeTargets.CheckLock(context, shape, ShapeLockFlags.Select, "select", operation.OverrideLocks, pointer);
        }
    }

    public static void Apply(DeleteElementOperation operation, ApplyContext context)
    {
        List<Shape> shapes = DeleteObjectApplier.Apply(operation.Targets, context);
        var trees = new List<ShapeTree>();

        // The refs are taken before anything is removed. A group that loses its last shape goes too (FR-SHP-207).
        var doomed = new List<(Shape Shape, ElementRef Ref)>();
        foreach (Shape shape in shapes)
        {
            if (!trees.Contains(shape.Tree!))
            {
                trees.Add(shape.Tree!);
            }

            foreach (Shape member in ShapeCollection.ListSubtrees([shape]))
            {
                doomed.Add((member, ElementRef.Of(member)));
            }
        }

        var ancestors = new List<(Shape Shape, ElementRef Ref)>();
        foreach (Shape shape in shapes)
        {
            for (object? parent = shape.Parent; parent is GroupShape group; parent = group.Parent)
            {
                ancestors.Add((group, ElementRef.Of(group)));
            }
        }

        // The groups that will be empty, innermost first, are described while they are whole.
        var leaving = new HashSet<Shape>(doomed.ConvertAll(static entry => entry.Shape), ReferenceEqualityComparer.Instance);
        foreach ((Shape group, ElementRef reference) in ancestors)
        {
            if (((GroupShape)group).Shapes.All(leaving.Contains))
            {
                _ = leaving.Add(group);
                context.ReportChanging(reference);
            }
        }

        foreach ((_, ElementRef reference) in doomed)
        {
            context.ReportChanging(reference);
        }

        var connectors = ConnectorChanges.Capture(context, trees, shapes);
        foreach (Shape shape in shapes)
        {
            // A target inside a target group is gone already.
            if (shape.Tree is not null)
            {
                _ = ShapeTargets.SiblingsOf(shape).Remove(shape);
            }
        }

        foreach ((_, ElementRef reference) in doomed)
        {
            context.ReportDeleted(reference);
        }

        foreach ((Shape group, ElementRef reference) in ancestors)
        {
            if (group.Tree is null)
            {
                context.ReportDeleted(reference);
            }
        }

        connectors.Report(context);
    }
}
