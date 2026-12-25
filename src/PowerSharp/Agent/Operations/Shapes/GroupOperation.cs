// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>The <c>group</c> operation: two or more shapes of one parent become a group (spec 09 section 12.3, FR-SHP-418).</summary>
public sealed record GroupOperation() : DeckOperation("group")
{
    /// <summary>Gets the refs of the shapes.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the name of the group, or <see langword="null"/> for the default name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets a value indicating whether the grouping locks of the shapes are ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class GroupOperations
{
    public static void Validate(GroupOperation operation, ValidationContext context)
    {
        var shapes = new List<Shape>();
        var seen = new HashSet<Shape>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < (operation.Targets?.Count ?? 0); i++)
        {
            string pointer = "/targets/" + i.ToString(CultureInfo.InvariantCulture);
            if (!context.TryResolveTarget(operation.Targets![i], pointer, out Shape? shape))
            {
                return;
            }

            if (!seen.Add(shape))
            {
                context.Report(PsaCodes.ValueOutOfRange, pointer, "The shape is listed twice in targets.", ElementRef.Of(shape).ToString(), ["distinct shapes"], null, "List each shape once.");
                return;
            }

            shapes.Add(shape);
        }

        if (shapes.Count < 2 || shapes.Exists(shape => !ReferenceEquals(shape.Parent, shapes[0].Parent)))
        {
            _ = ShapeOperationErrors.Report(context, "/targets", ShapeOperationErrors.GroupingNeedsTwo(
                [.. shapes.ConvertAll(static shape => (ElementRef.Of(shape).ToString(), shape.Parent is GroupShape parent ? ElementRef.Of(parent).ToString() : shape.Tree!.DiagnosticName))]));
            return;
        }

        List<Shape> placeholders = shapes.FindAll(static shape => shape.Placeholder is not null);
        if (placeholders.Count > 0)
        {
            _ = ShapeOperationErrors.Report(context, "/targets", ShapeOperationErrors.PlaceholdersCannotBeGrouped(placeholders.ConvertAll(static shape => ElementRef.Of(shape).ToString())));
            return;
        }

        for (int i = 0; i < shapes.Count; i++)
        {
            _ = ShapeTargets.CheckLock(context, shapes[i], ShapeLockFlags.Grouping, "grouping", operation.OverrideLocks, "/targets/" + i.ToString(CultureInfo.InvariantCulture));
        }
    }

    public static void Apply(GroupOperation operation, ApplyContext context)
    {
        List<Shape> shapes = ShapeTargets.Of(context, operation.Targets);
        GroupShape group = shapes[0].Tree!.Group(shapes);
        if (operation.Name is { } name)
        {
            group.Name = name;
        }

        context.ReportCreated(ElementRef.Of(group));
    }
}
