// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Serialization;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>What <see cref="SetZOrderOperation"/> does with its targets (FR-SHP-417).</summary>
public enum ZOrderAction
{
    /// <summary>In front of every other shape of the parent.</summary>
    BringToFront,

    /// <summary>Behind every other shape of the parent.</summary>
    SendToBack,

    /// <summary>One step toward the front.</summary>
    BringForward,

    /// <summary>One step toward the back.</summary>
    SendBackward,

    /// <summary>To the position <see cref="SetZOrderOperation.Index"/>.</summary>
    MoveTo,
}

/// <summary>Changes the z-order of shapes of one parent (spec 09 section 12.3, FR-SHP-417); the targets keep their order among each other.</summary>
public sealed record SetZOrderOperation() : DeckOperation("setZOrder")
{
    /// <summary>Gets the refs of the shapes, which have the same parent.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets what to do.</summary>
    [JsonConverter(typeof(ZOrderActionConverter))]
    public required ZOrderAction Action { get; init; }

    /// <summary>Gets the position of the backmost target for <see cref="ZOrderAction.MoveTo"/>; 0 is the back.</summary>
    public int? Index { get; init; }

    /// <summary>Gets how far a step forward or backward goes; to the next overlapping shape by default.</summary>
    [JsonConverter(typeof(ZOrderStepConverter))]
    public ZOrderStep Step { get; init; }
}

internal static class ZOrderOperations
{
    public static void Validate(SetZOrderOperation operation, ValidationContext context)
    {
        List<Shape>? shapes = ShapeTargets.Resolve(context, operation.Targets);
        if (operation.Action == ZOrderAction.MoveTo)
        {
            if (operation.Index is not { } index)
            {
                context.Report(PsaCodes.SchemaViolation, "/index", "moveTo needs index.", null, ["index"], "none", "Give the zero-based position for the backmost target; 0 is the back.");
            }
            else if (shapes is not null)
            {
                _ = context.CheckIndex(index, ShapeTargets.SiblingsOf(shapes[0]).Count - shapes.Count + 1, allowEnd: false, "/index");
            }
        }
        else if (operation.Index is not null)
        {
            context.Report(PsaCodes.SchemaViolation, "/index", "index is only used by moveTo.", null, ["no index"], "index", "Remove index, or set action to moveTo.");
        }
    }

    public static void Apply(SetZOrderOperation operation, ApplyContext context)
    {
        List<Shape> shapes = ShapeTargets.Of(context, operation.Targets);
        ShapeCollection siblings = ShapeTargets.SiblingsOf(shapes[0]);
        int[] before = new int[shapes.Count];
        for (int i = 0; i < before.Length; i++)
        {
            before[i] = siblings.IndexOf(shapes[i]);
        }

        switch (operation.Action)
        {
            case ZOrderAction.BringToFront:
                siblings.BringToFront(shapes);
                break;
            case ZOrderAction.SendToBack:
                siblings.SendToBack(shapes);
                break;
            case ZOrderAction.BringForward:
                siblings.BringForward(shapes, operation.Step);
                break;
            case ZOrderAction.SendBackward:
                siblings.SendBackward(shapes, operation.Step);
                break;
            default:
                MoveTo(siblings, shapes, operation.Index!.Value);
                break;
        }

        for (int i = 0; i < before.Length; i++)
        {
            if (siblings.IndexOf(shapes[i]) != before[i])
            {
                context.ReportChanged(ElementRef.Of(shapes[i]));
            }
        }
    }

    // The targets first go to the back, in their order; then the frontmost of them moves first to its place.
    private static void MoveTo(ShapeCollection siblings, List<Shape> shapes, int index)
    {
        if (shapes.Count == 1)
        {
            int from = siblings.IndexOf(shapes[0]);
            if (from != index)
            {
                siblings.Move(from, index);
            }

            return;
        }

        siblings.SendToBack(shapes);
        for (int i = shapes.Count - 1; i >= 0 && index > 0; i--)
        {
            siblings.Move(i, index + i);
        }
    }
}
