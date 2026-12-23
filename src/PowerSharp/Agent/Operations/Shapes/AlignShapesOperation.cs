// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>
/// Aligns shapes of one parent by moving them (spec 09 section 12.3, FR-SHP-424). The shapes of a group are aligned in the space of the group
/// (FR-SHP-236), so in a turned or flipped group left is not left on the slide.
/// </summary>
public sealed record AlignShapesOperation() : DeckOperation("alignShapes")
{
    /// <summary>Gets the refs of the shapes, which have the same parent.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the edge or center line to align.</summary>
    [JsonConverter(typeof(ShapeAlignmentConverter))]
    public required ShapeAlignment Alignment { get; init; }

    /// <summary>Gets what the shapes are aligned against; the union of the targets by default.</summary>
    [JsonConverter(typeof(AlignReferenceConverter))]
    public AlignReference RelativeTo { get; init; }

    /// <summary>Gets the ref of the target that stays, for <see cref="AlignReference.KeyShape"/>.</summary>
    public string? KeyShape { get; init; }

    /// <summary>Gets what is measured; the rotated frame by default.</summary>
    [JsonConverter(typeof(BoundsKindConverter))]
    public BoundsKind? Bounds { get; init; }

    /// <summary>
    /// Gets the snapping options: after aligning, the line the shapes share snaps to the other shapes of the parent or to the slide, and the shapes move
    /// with it. Nothing snaps when the shapes are aligned to a key shape, which stays where it is.
    /// </summary>
    public SnapJson? Snap { get; init; }

    /// <summary>Gets a value indicating whether move locks of the shapes are ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class AlignOperations
{
    public static void Validate(AlignShapesOperation operation, ValidationContext context)
    {
        List<Shape>? shapes = ShapeTargets.Resolve(context, operation.Targets);
        SnapOperations.Validate(operation.Snap, context, context.Presentation.SlideSize.Width);
        Shape? key = null;
        if (operation.RelativeTo == AlignReference.KeyShape)
        {
            if (operation.KeyShape is null)
            {
                context.Report(PsaCodes.SchemaViolation, "/keyShape", "relativeTo keyShape needs keyShape.", null, ["a ref of one of the targets"], "none", "Set keyShape to the ref of the target that stays.");
                return;
            }

            if (!context.TryResolveTarget(operation.KeyShape, "/keyShape", out key))
            {
                return;
            }

            if (shapes is not null && !shapes.Contains(key))
            {
                context.Report(PsaCodes.ValueOutOfRange, "/keyShape", "The key shape is not one of the targets.", ElementRef.Of(key).ToString(), ["one of the targets"], operation.KeyShape, "Add the key shape to targets.");
                return;
            }
        }

        if (shapes is null || !CheckMoveLocks(context, shapes, operation.OverrideLocks))
        {
            return;
        }

        if (shapes.Count < 2 && operation.RelativeTo == AlignReference.Selection)
        {
            context.ReportWarning(
                ShapeOperationErrors.TooFewShapesCode,
                "/targets",
                PsaCodes.Format(ShapeOperationErrors.TooFewShapesCode, "One shape aligned to the selection does not move."),
                null,
                ["at least 2 targets"],
                "1",
                "Add targets, or set relativeTo to slide.");
            return;
        }

        Aligner.Plan plan = Aligner.CreatePlan(shapes[0].Tree!, shapes, operation.Alignment, Options(operation, key));
        CheckRange(context, plan.Moves);
    }

    public static void Apply(AlignShapesOperation operation, ApplyContext context)
    {
        List<Shape> shapes = ShapeTargets.Of(context, operation.Targets);
        Shape? key = operation.RelativeTo == AlignReference.KeyShape ? context.ResolveReference<Shape>(operation.KeyShape!) : null;
        ShapeFrame[] before = Frames(shapes);
        shapes[0].Tree!.Align(shapes, operation.Alignment, Options(operation, key));
        if (SnapOperations.Wanted(operation.Snap) && operation.RelativeTo != AlignReference.KeyShape)
        {
            Snap(operation, context, shapes);
        }

        ReportMoved(context, shapes, before);
    }

    // The shapes move together by the distance that puts the line they were aligned on onto a guide.
    private static void Snap(AlignShapesOperation operation, ApplyContext context, List<Shape> shapes)
    {
        if (shapes.Count == 0 || shapes[0].ParentCollection is not { } siblings)
        {
            return;
        }

        SlideSize slide = context.Presentation.SlideSize;
        GuideRect union = SmartGuides.BoundsOf(shapes[0]);
        foreach (Shape shape in shapes)
        {
            GuideRect bounds = SmartGuides.BoundsOf(shape);
            long left = Math.Min(union.X, bounds.X);
            long top = Math.Min(union.Y, bounds.Y);
            union = new GuideRect(left, top, Math.Max(union.X + union.Width, bounds.X + bounds.Width) - left, Math.Max(union.Y + union.Height, bounds.Y + bounds.Height) - top);
        }

        (GuideAxis axis, GuideLines line) = operation.Alignment switch
        {
            ShapeAlignment.Left => (GuideAxis.X, GuideLines.Low),
            ShapeAlignment.Center => (GuideAxis.X, GuideLines.Center),
            ShapeAlignment.Right => (GuideAxis.X, GuideLines.High),
            ShapeAlignment.Top => (GuideAxis.Y, GuideLines.Low),
            ShapeAlignment.Bottom => (GuideAxis.Y, GuideLines.High),
            _ => (GuideAxis.Y, GuideLines.Center),
        };
        var candidates = SmartGuides.Collect(siblings, shapes, shapes[0].ParentGroup is null ? new Size2D(slide.Width, slide.Height) : null);
        long at = union.Line(axis, line);
        if (candidates.Index(axis).Nearest(at, SnapOperations.Tolerance(operation.Snap!, slide.Width), -1) is not { } nearest)
        {
            SnapOperations.Report(context, []);
            return;
        }

        long delta = nearest.Line.Coordinate - at;
        if (delta != 0)
        {
            foreach (Shape shape in shapes)
            {
                ShapeFrame frame = shape.GetEffectiveFrame().Value;
                shape.Transform = new DeclaredTransform(
                    new Point2D(new Length(frame.X.Emu + (axis == GuideAxis.X ? delta : 0)), new Length(frame.Y.Emu + (axis == GuideAxis.Y ? delta : 0))),
                    null,
                    null,
                    null,
                    null);
            }
        }

        SnapOperations.Report(context, [nearest.Line]);
    }

    public static bool CheckMoveLocks(ValidationContext context, List<Shape> shapes, bool overrideLocks)
    {
        bool free = true;
        for (int i = 0; i < shapes.Count; i++)
        {
            free &= ShapeTargets.CheckLock(context, shapes[i], ShapeLockFlags.Move, "move", overrideLocks, "/targets/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return free;
    }

    // The new positions must stay in the coordinate range, or the applier would fail.
    public static void CheckRange(ValidationContext context, IReadOnlyList<(Shape Shape, Length X, Length Y)> moves)
    {
        foreach ((Shape shape, Length x, Length y) in moves)
        {
            ShapeFrame frame = shape.GetEffectiveFrame().Value;
            foreach (long position in (long[])[frame.X.Emu + x.Emu, frame.Y.Emu + y.Emu])
            {
                if (position < Length.MinCoordinate.Emu || position > Length.MaxCoordinate.Emu)
                {
                    string target = ElementRef.Of(shape).ToString();
                    _ = ShapeOperationErrors.Report(context, "/targets", ShapeOperationErrors.CoordinateOutOfRange(position), target);
                    return;
                }
            }
        }
    }

    public static ShapeFrame[] Frames(List<Shape> shapes)
    {
        var frames = new ShapeFrame[shapes.Count];
        for (int i = 0; i < frames.Length; i++)
        {
            frames[i] = shapes[i].GetEffectiveFrame().Value;
        }

        return frames;
    }

    public static void ReportMoved(ApplyContext context, List<Shape> shapes, ShapeFrame[] before)
    {
        for (int i = 0; i < before.Length; i++)
        {
            ShapeFrame frame = shapes[i].GetEffectiveFrame().Value;
            if (frame.X != before[i].X || frame.Y != before[i].Y)
            {
                context.ReportChanged(ElementRef.Of(shapes[i]));
            }
        }
    }

    private static AlignOptions Options(AlignShapesOperation operation, Shape? key)
    {
        return new AlignOptions { RelativeTo = operation.RelativeTo, KeyShape = key, Bounds = operation.Bounds };
    }
}
