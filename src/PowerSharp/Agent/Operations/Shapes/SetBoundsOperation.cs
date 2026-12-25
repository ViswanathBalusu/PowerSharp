// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Which point of the frame x and y of <see cref="SetBoundsOperation"/> give.</summary>
public enum BoundsAnchor
{
    /// <summary>The top left corner.</summary>
    TopLeft,

    /// <summary>The center.</summary>
    Center,
}

/// <summary>What the connectors glued to a shape do when <see cref="SetBoundsOperation"/> changes it.</summary>
public enum BoundsConnectorMode
{
    /// <summary>They are routed again between the same sites.</summary>
    Follow,

    /// <summary>They also take the nearest sites.</summary>
    Reroute,

    /// <summary>They stay where they are.</summary>
    None,
}

/// <summary>Snapping to other shapes and to the slide (spec 09 section 6.13): an object asks for it unless <see cref="Enabled"/> is <see langword="false"/>.</summary>
public sealed record SnapJson
{
    /// <summary>Gets a value indicating whether snapping is wanted.</summary>
    public bool? Enabled { get; init; }

    /// <summary>Gets the largest distance that snaps; 4 points by default.</summary>
    public LengthJson? Tolerance { get; init; }
}

/// <summary>
/// Moves and resizes a shape (spec 09 section 12.3, FR-SHP-414). The values are those of the frame without rotation, in the space of the
/// parent: inside a group that is the space of the group. An omitted x or y keeps the anchor point where it is.
/// </summary>
public sealed record SetBoundsOperation() : DeckOperation("setBounds")
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the horizontal position of the anchor point.</summary>
    public LengthJson? X { get; init; }

    /// <summary>Gets the vertical position of the anchor point.</summary>
    public LengthJson? Y { get; init; }

    /// <summary>Gets the width.</summary>
    public LengthJson? Width { get; init; }

    /// <summary>Gets the height.</summary>
    public LengthJson? Height { get; init; }

    /// <summary>Gets the anchor point; the top left corner by default.</summary>
    [JsonConverter(typeof(BoundsAnchorConverter))]
    public BoundsAnchor Anchor { get; init; }

    /// <summary>Gets a value indicating whether the aspect ratio is kept: one size gives the other; two sizes are the box the shape is fitted into.</summary>
    public bool KeepAspect { get; init; }

    /// <summary>
    /// Gets the snapping options. A move snaps the edges and middles of the shape, a resize the edges that move; the result data lists the guides. A
    /// shape that keeps its aspect ratio or is turned snaps only when it moves.
    /// </summary>
    public SnapJson? Snap { get; init; }

    /// <summary>Gets what glued connectors do; follow by default.</summary>
    [JsonConverter(typeof(BoundsConnectorModeConverter))]
    public BoundsConnectorMode Connectors { get; init; }

    /// <summary>Gets a value indicating whether move, resize and aspect ratio locks are ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal sealed class BoundsAnchorConverter() : JsonStringEnumConverter<BoundsAnchor>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class BoundsConnectorModeConverter() : JsonStringEnumConverter<BoundsConnectorMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class SetBoundsOperations
{
    public static void Validate(SetBoundsOperation operation, ValidationContext context)
    {
        if (operation.X is null && operation.Y is null && operation.Width is null && operation.Height is null)
        {
            context.Report(PsaCodes.SchemaViolation, "/x", "setBounds needs x, y, width or height.", null, ["x", "y", "width", "height"], "none", "Give at least one of x, y, width and height.");
        }

        if (!context.TryResolveTarget(operation.Target, "/target", out Shape? shape))
        {
            return;
        }

        if (shape is { ParentGroup: null, Tree.Parent: ChartUserShapes })
        {
            context.Report(PsaCodes.WrongTargetKind, "/target", "A shape that is drawn on a chart stands where its anchor says, in fractions of the chart.", ElementRef.Of(shape).ToString(), ["a shape of a slide"], "a shape of a chart", "Delete the shape with deleteElement and add it at its new place with addChartShape.");
            return;
        }

        SlideSize slide = context.Presentation.SlideSize;
        SnapOperations.Validate(operation.Snap, context, slide.Width);
        bool ok = Resolve(context, operation.X, "/x", slide.Width, size: false, out long? x);
        ok &= Resolve(context, operation.Y, "/y", slide.Height, size: false, out long? y);
        ok &= Resolve(context, operation.Width, "/width", slide.Width, size: true, out long? width);
        ok &= Resolve(context, operation.Height, "/height", slide.Height, size: true, out long? height);
        if (!ok)
        {
            return;
        }

        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        Plan plan = Compute(operation, shape, frame, x, y, width, height);
        if (!context.HasErrors)
        {
            plan = Snap(operation, shape, frame, plan, slide, out _);
        }
        foreach (long position in (ReadOnlySpan<long>)[plan.X, plan.Y, plan.Width, plan.Height])
        {
            if (position < Length.MinCoordinate.Emu || position > Length.MaxCoordinate.Emu)
            {
                _ = ShapeOperationErrors.Report(context, "/target", ShapeOperationErrors.CoordinateOutOfRange(position), ElementRef.Of(shape).ToString());
                return;
            }
        }

        if ((x is not null || y is not null) && (plan.X != frame.X.Emu || plan.Y != frame.Y.Emu))
        {
            _ = ShapeTargets.CheckLock(context, shape, ShapeLockFlags.Move, "move", operation.OverrideLocks, "/target");
        }

        if (plan.Width != frame.Width.Emu || plan.Height != frame.Height.Emu)
        {
            _ = ShapeTargets.CheckLock(context, shape, ShapeLockFlags.Resize, "resize", operation.OverrideLocks, "/target");
        }

        if (plan.AspectAdjusted)
        {
            string target = ElementRef.Of(shape).ToString();
            ShapeProblem locked = ShapeOperationErrors.ShapeLocked("aspectRatio", target);
            context.ReportWarning(
                locked.Code,
                "/target",
                PsaCodes.Format(locked.Code, "The shape keeps its aspect ratio, so its size became " + Text(plan.Width) + " by " + Text(plan.Height) + " EMU."),
                target,
                locked.Expected,
                Text(plan.Width) + " x " + Text(plan.Height),
                locked.Hint);
        }
    }

    public static void Apply(SetBoundsOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        SlideSize slide = context.Presentation.SlideSize;
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        Plan plan = Compute(
            operation,
            shape,
            frame,
            operation.X?.Resolve(slide.Width).Emu,
            operation.Y?.Resolve(slide.Height).Emu,
            operation.Width?.Resolve(slide.Width).Emu,
            operation.Height?.Resolve(slide.Height).Emu);
        plan = Snap(operation, shape, frame, plan, slide, out IReadOnlyList<GuideLine>? guides);
        if (guides is not null)
        {
            SnapOperations.Report(context, guides);
        }

        if (plan.X == frame.X.Emu && plan.Y == frame.Y.Emu && plan.Width == frame.Width.Emu && plan.Height == frame.Height.Emu)
        {
            return;
        }

        var connectors = ConnectorChanges.Capture(context, [shape.Tree!], [shape]);
        Presentation presentation = context.Presentation;
        ConnectorUpdate previous = presentation.ConnectorUpdate;
        presentation.ConnectorUpdate = operation.Connectors switch
        {
            BoundsConnectorMode.Reroute => ConnectorUpdate.Reroute,
            BoundsConnectorMode.None => ConnectorUpdate.None,
            _ => ConnectorUpdate.FollowEndpoints,
        };
        try
        {
            shape.Transform = new DeclaredTransform(
                new Point2D(new Length(plan.X), new Length(plan.Y)),
                new Size2D(new Length(plan.Width), new Length(plan.Height)),
                null,
                null,
                null);
        }
        finally
        {
            presentation.ConnectorUpdate = previous;
        }

        context.ReportChanged(ElementRef.Of(shape));
        connectors.Report(context);
    }

    private static bool Resolve(ValidationContext context, LengthJson? value, string pointer, Length reference, bool size, out long? emu)
    {
        emu = null;
        if (value is null)
        {
            return true;
        }

        if (!value.TryResolve(context, pointer, reference, out Length length))
        {
            return false;
        }

        if (size && length.Emu < 0)
        {
            return context.CheckRange(length, Length.Zero, Length.MaxCoordinate, pointer);
        }

        if (length < Length.MinCoordinate || length > Length.MaxCoordinate)
        {
            _ = ShapeOperationErrors.Report(context, pointer, ShapeOperationErrors.CoordinateOutOfRange(length.Emu));
            return false;
        }

        emu = length.Emu;
        return true;
    }

    private static Plan Compute(SetBoundsOperation operation, Shape shape, ShapeFrame frame, long? x, long? y, long? width, long? height)
    {
        long oldWidth = frame.Width.Emu;
        long oldHeight = frame.Height.Emu;
        long newWidth = width ?? oldWidth;
        long newHeight = height ?? oldHeight;
        bool locked = !operation.OverrideLocks && (shape.Locks & ShapeLockFlags.AspectRatio) != 0;
        bool adjusted = false;
        if ((operation.KeepAspect || locked) && (width is not null || height is not null) && oldWidth > 0 && oldHeight > 0)
        {
            double scale = width is { } w && height is { } h
                ? Math.Min((double)w / oldWidth, (double)h / oldHeight)
                : width is { } only ? (double)only / oldWidth : (double)height!.Value / oldHeight;
            long keptWidth = (long)Math.Round(oldWidth * scale, MidpointRounding.AwayFromZero);
            long keptHeight = (long)Math.Round(oldHeight * scale, MidpointRounding.AwayFromZero);
            adjusted = !operation.KeepAspect && (keptWidth != newWidth || keptHeight != newHeight);
            (newWidth, newHeight) = (keptWidth, keptHeight);
        }

        bool center = operation.Anchor == BoundsAnchor.Center;
        long newX = center ? (x ?? (frame.X.Emu + (oldWidth / 2))) - (newWidth / 2) : x ?? frame.X.Emu;
        long newY = center ? (y ?? (frame.Y.Emu + (oldHeight / 2))) - (newHeight / 2) : y ?? frame.Y.Emu;
        return new Plan(newX, newY, newWidth, newHeight, adjusted);
    }

    // Snapping changes what the operation states: a position it moves, or an edge it moves.
    private static Plan Snap(SetBoundsOperation operation, Shape shape, ShapeFrame frame, Plan plan, SlideSize slide, out IReadOnlyList<GuideLine>? guides)
    {
        guides = null;
        if (!SnapOperations.Wanted(operation.Snap) || shape.ParentCollection is not { } siblings)
        {
            return plan;
        }

        var candidates = SmartGuides.Collect(siblings, [shape], shape.ParentGroup is null ? new Size2D(slide.Width, slide.Height) : null);
        long tolerance = SnapOperations.Tolerance(operation.Snap!, slide.Width);
        var planned = new GuideRect(plan.X, plan.Y, plan.Width, plan.Height);
        SnapResult result;
        if (plan.Width == frame.Width.Emu && plan.Height == frame.Height.Emu)
        {
            GuideRect covered = SmartGuides.BoundsOf(planned, frame.Rotation.Degrees);
            result = SnapSolver.Move(candidates, covered, tolerance, operation.X is not null, operation.Y is not null);
            planned = planned with { X = planned.X + result.Bounds.X - covered.X, Y = planned.Y + result.Bounds.Y - covered.Y };
        }
        else if (frame.Rotation.Units == 0 && !operation.KeepAspect && (operation.OverrideLocks || (shape.Locks & ShapeLockFlags.AspectRatio) == 0))
        {
            result = SnapSolver.Resize(
                candidates,
                planned,
                Moving(frame.X.Emu, frame.Width.Emu, plan.X, plan.Width),
                Moving(frame.Y.Emu, frame.Height.Emu, plan.Y, plan.Height),
                operation.Anchor == BoundsAnchor.Center,
                tolerance);
            planned = result.Bounds;
        }
        else
        {
            guides = [];
            return plan;
        }

        guides = result.Guides;
        return plan with { X = planned.X, Y = planned.Y, Width = planned.Width, Height = planned.Height };

        static GuideLines Moving(long oldLow, long oldExtent, long low, long extent)
        {
            return (low != oldLow ? GuideLines.Low : GuideLines.None) | (low + extent != oldLow + oldExtent ? GuideLines.High : GuideLines.None);
        }
    }

    private static string Text(long value)
    {
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private readonly record struct Plan(long X, long Y, long Width, long Height, bool AspectAdjusted);
}
