// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>How far the copy of <see cref="DuplicateShapeOperation"/> is from the original, on the slide.</summary>
public sealed record ShapeOffsetJson
{
    /// <summary>Gets the distance to the right, negative for left; a percentage is of the slide width, and the default is 0.</summary>
    public LengthJson? Dx { get; init; }

    /// <summary>Gets the distance down, negative for up; a percentage is of the slide height, and the default is 0.</summary>
    public LengthJson? Dy { get; init; }
}

/// <summary>Copies a shape with everything inside it, in its parent or into another parent (spec 09 section 12.3, FR-SHP-413).</summary>
/// <remarks>
/// The copy has the name of the original and new IDs, and connector ends that lead outside the copy are free (FR-SHP-253). In another parent it looks as large as the original and is at the same place of the
/// slide, moved by <see cref="Offset"/>. The result lists the ref of the copy as created.
/// </remarks>
public sealed record DuplicateShapeOperation() : DeckOperation("duplicateShape")
{
    /// <summary>Gets the ref of the shape to copy.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the ref of the slide, layout, master, notes page or group that gets the copy; the default is the parent of the original.</summary>
    public string? ToParent { get; init; }

    /// <summary>Gets the distance from the original; the default is 12 points right and down on the same slide, and none on another one.</summary>
    public ShapeOffsetJson? Offset { get; init; }

    /// <summary>Gets the z position among the shapes of the parent; 0 is the back and the default is the front.</summary>
    public int? ZIndex { get; init; }
}

internal static class DuplicateShapeOperations
{
    private const long DefaultOffset = 12 * 12_700;

    public static void Validate(DuplicateShapeOperation operation, ValidationContext context)
    {
        SlideSize slide = context.Presentation.SlideSize;
        bool ok = true;
        if (operation.Offset is { } offset)
        {
            ok &= offset.Dx is null || BoundsJson.TryResolveCoordinate(context, offset.Dx, "/offset/dx", slide.Width, out _);
            ok &= offset.Dy is null || BoundsJson.TryResolveCoordinate(context, offset.Dy, "/offset/dy", slide.Height, out _);
        }

        ok &= context.TryResolveTarget(operation.Target, "/target", out Shape? source);
        ShapeCollection? parent = operation.ToParent is { } toParent
            ? AddShapeOperations.CheckParent(toParent, "/toParent", context)
            : source is null ? null : ShapeTargets.SiblingsOf(source);
        if (parent is null)
        {
            return;
        }

        if (operation.ZIndex is { } index && (index < 0 || index > parent.Count))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/zIndex", "zIndex is outside the shapes of the parent.", null, ["0 to " + Number(parent.Count)], Number(index), "Use a position from 0 (back) to the count of shapes, or leave zIndex out.");
        }

        if (source is null || !ok)
        {
            return;
        }

        string target = ElementRef.Of(source).ToString();
        if (source.Placeholder is not null && parent.Owner is GroupShape)
        {
            context.Report(PsaCodes.WrongTargetKind, "/target", "A group cannot hold a placeholder.", target, ["a shape that is no placeholder"], "placeholder", "Copy the placeholder to a slide, or copy another shape into the group.");
            return;
        }

        (long dx, long dy) = OffsetOf(operation, source, parent, slide);
        var pose = ShapePose.Of(source);
        foreach (double position in (ReadOnlySpan<double>)[pose.CenterX + dx - (pose.Width / 2), pose.CenterY + dy - (pose.Height / 2)])
        {
            if (position < Length.MinCoordinate.Emu || position > Length.MaxCoordinate.Emu)
            {
                _ = ShapeOperationErrors.Report(context, "/offset", ShapeOperationErrors.CoordinateOutOfRange((long)position), target);
                return;
            }
        }

        try
        {
            _ = FrameIn(source, parent, dx, dy);
        }
        catch (ArgumentOutOfRangeException)
        {
            // On the slide the place is fine, but a group with a very small scale cannot express it.
            context.Report(PsaCodes.ValueOutOfRange, "/toParent", "The copy would be outside the coordinates of the group.", target, ["a group near the shape"], null, "Copy the shape to the slide, or give an offset that leads to the group.");
        }
    }

    public static void Apply(DuplicateShapeOperation operation, ApplyContext context)
    {
        Shape source = context.ResolveReference<Shape>(operation.Target);
        ShapeCollection parent = operation.ToParent is { } toParent ? AddShapeOperations.ParentOf(context.ResolveReference<object>(toParent))! : ShapeTargets.SiblingsOf(source);
        (long dx, long dy) = OffsetOf(operation, source, parent, context.Presentation.SlideSize);

        // Measured before the copy is made, which may go into a group of the original.
        ShapeFrame frame = FrameIn(source, parent, dx, dy);
        Shape clone = parent.InsertClone(operation.ZIndex ?? parent.Count, source);
        ShapeFrame current = clone.GetEffectiveFrame().Value;
        if (current != frame)
        {
            clone.Transform = new DeclaredTransform(
                frame.Offset,
                current.Extent == frame.Extent ? null : frame.Extent,
                current.Rotation == frame.Rotation ? null : frame.Rotation,
                current.FlipHorizontal == frame.FlipHorizontal ? null : frame.FlipHorizontal,
                current.FlipVertical == frame.FlipVertical ? null : frame.FlipVertical);
        }

        context.ReportCreated(ElementRef.Of(clone));
    }

    private static (long Dx, long Dy) OffsetOf(DuplicateShapeOperation operation, Shape source, ShapeCollection parent, SlideSize slide)
    {
        if (operation.Offset is { } offset)
        {
            return (offset.Dx?.Resolve(slide.Width).Emu ?? 0, offset.Dy?.Resolve(slide.Height).Emu ?? 0);
        }

        ShapeTree? tree = parent.Owner as ShapeTree ?? (parent.Owner as GroupShape)?.Tree;
        return ReferenceEquals(tree, source.Tree) ? (DefaultOffset, DefaultOffset) : (0, 0);
    }

    // The frame of the copy in the coordinates of its parent: the place of the original on the slide, moved by the offset.
    private static ShapeFrame FrameIn(Shape source, ShapeCollection parent, long dx, long dy)
    {
        var group = parent.Owner as GroupShape;
        ShapeFrame own = source.GetEffectiveFrame().Value;
        bool sameSpace = ReferenceEquals(group, source.ParentGroup);
        if (sameSpace && ((dx == 0 && dy == 0) || group is null))
        {
            return new ShapeFrame(new Length(own.X.Emu + dx), new Length(own.Y.Emu + dy), own.Width, own.Height, own.Rotation, own.FlipHorizontal, own.FlipVertical);
        }

        var pose = ShapePose.Of(source);
        ShapeFrame placed = (pose with { CenterX = pose.CenterX + dx, CenterY = pose.CenterY + dy }).ToFrameIn(group);

        // In the same group only the position changes; the size must not drift by the rounding.
        return sameSpace ? new ShapeFrame(placed.X, placed.Y, own.Width, own.Height, own.Rotation, own.FlipHorizontal, own.FlipVertical) : placed;
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
