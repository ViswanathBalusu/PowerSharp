// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Renames a shape (spec 09 section 12.3, FR-SHP-432).</summary>
public sealed record SetShapeNameOperation() : DeckOperation("setShapeName")
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the new name: 1 to 255 characters without control characters.</summary>
    public required string Name { get; init; }
}

internal static class ShapeNameOperations
{
    private const int MaxName = 255;

    public static void Validate(SetShapeNameOperation operation, ValidationContext context)
    {
        string name = operation.Name;
        if (name.Length is 0 or > MaxName || name.Any(char.IsControl))
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/name", "A name is 1 to 255 characters without control characters.", null, ["1 to 255 characters"],
                name.Length.ToString(CultureInfo.InvariantCulture) + " characters", "Give a shorter name without control characters.");
            return;
        }

        if (context.TryResolveTarget(operation.Target, "/target", out Shape? shape) && NamesOfOthers(shape) is { } taken && taken.Contains(name))
        {
            int number = 2;
            string suggestion;
            do
            {
                suggestion = string.Create(CultureInfo.InvariantCulture, $"{name} {number++}");
            }
            while (taken.Contains(suggestion));

            _ = ShapeOperationErrors.Report(context, "/name", ShapeOperationErrors.DuplicateShapeName(name, suggestion), ElementRef.Of(shape).ToString());
        }
    }

    public static void Apply(SetShapeNameOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        if (!string.Equals(shape.Name, operation.Name, StringComparison.Ordinal))
        {
            shape.Name = operation.Name;
            context.ReportChanged(ElementRef.Of(shape));
        }
    }

    // The names of the other shapes of the page, groups and their members included.
    private static HashSet<string>? NamesOfOthers(Shape shape)
    {
        return shape.Tree is { } tree
            ? tree.Descendants().Where(other => !ReferenceEquals(other, shape)).Select(static other => other.Name).ToHashSet(StringComparer.Ordinal)
            : null;
    }
}
