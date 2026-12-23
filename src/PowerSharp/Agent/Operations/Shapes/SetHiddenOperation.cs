// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Hides shapes or shows them again (spec 09 section 12.3, FR-SHP-432).</summary>
public sealed record SetHiddenOperation() : DeckOperation("setHidden")
{
    /// <summary>Gets the refs of the shapes.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets a value indicating whether the shapes are hidden.</summary>
    public required bool Hidden { get; init; }
}

internal static class HiddenOperations
{
    public static void Validate(SetHiddenOperation operation, ValidationContext context)
    {
        if (operation.Targets.Count == 0)
        {
            context.Report(PsaCodes.SchemaViolation, "/targets", "targets is empty; list the refs of one or more shapes.", null, ["one or more shape refs"], "none", "Give targets as a list of shape refs such as slide:257/shape:4.");
            return;
        }

        for (int i = 0; i < operation.Targets.Count; i++)
        {
            _ = context.TryResolveTarget(operation.Targets[i], "/targets/" + i.ToString(CultureInfo.InvariantCulture), out Shape? _);
        }
    }

    public static void Apply(SetHiddenOperation operation, ApplyContext context)
    {
        foreach (Shape shape in ShapeTargets.Of(context, operation.Targets))
        {
            if (shape.IsHidden != operation.Hidden)
            {
                shape.IsHidden = operation.Hidden;
                context.ReportChanged(ElementRef.Of(shape));
            }
        }
    }
}
