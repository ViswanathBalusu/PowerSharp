// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using PowerSharp.Formats.InkML;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <content>
/// What the writer needs to know about edits (T15.12.06, FR-MED-187, SR-MED-073): the part the traces were read from, which element each trace came
/// from, and how the frame follows the ink.
/// </content>
public sealed partial class InkShape
{
    // Placeholders that no package uses: an ID such as rId1 would lead to some other part if a save forgot to replace it.
    private const string NewRelationshipId = "rIdNewInk";
    private const string NewPartName = "/ppt/ink/newInk.xml";

    // Parallel to _traces: the element a trace was read from, or null for a trace that was added. Null stands for "all were added".
    private ReadOnlyCollection<InkTraceElement?>? _origins;
    private InkPartSource? _source;
    private ReadOnlyCollection<InkTrace> _tracesAsRead = s_noTraces;

    // What the transform of the shape was before the first edit and is after the last one, or null before any.
    private FollowedFrame? _frame;

    /// <summary>Gets the part the traces were read from, or <see langword="null"/> for ink that was created.</summary>
    internal InkPartSource? Source => _source;

    /// <summary>Gets the traces as they were read, parallel to <see cref="InkPartSource.Elements"/> of <see cref="Source"/>.</summary>
    internal IReadOnlyList<InkTrace> TracesAsRead => _tracesAsRead;

    /// <summary>
    /// Gets a value indicating whether the ink has no part in a package yet: it was made by <see cref="ShapeCollection.AddInk"/>. Its
    /// <see cref="ContentPart.Target"/> then holds the relationship type and the content type to write, and a relationship ID and a part name that the
    /// save replaces with ones that are free in the package.
    /// </summary>
    internal bool IsNewPart { get; private set; }

    /// <summary>Leaves the part that the shape was read from, because its package does not become a part of the presentation. The save writes the ink, with what that part held beside the traces, to a new one.</summary>
    internal void LeavePart()
    {
        Target = new PartReference(NewRelationshipId, InkMLWriter.RelationshipType, NewPartName, InkContentPartMapping.InkMlContentType);
        IsNewPart = true;
    }

    /// <summary>Gets the element that a trace was read from.</summary>
    /// <param name="index">The index of the trace in <see cref="Traces"/>.</param>
    /// <returns>The element, or <see langword="null"/> for a trace that was added.</returns>
    internal InkTraceElement? GetOrigin(int index)
    {
        return _origins?[index];
    }

    /// <summary>
    /// Records the part that the traces of this shape were read from. A reader calls it once, right after it made the shape; without it the writer cannot
    /// keep what the part holds and writes a new one.
    /// </summary>
    /// <param name="source">The part, with one element for each trace of the shape.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> does not have one element for each trace.</exception>
    internal void SetSource(InkPartSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Elements.Count != _traces.Count)
        {
            throw new ArgumentException("The source has one element for each trace of the shape.", nameof(source));
        }

        _source = source;
        _origins = new ReadOnlyCollection<InkTraceElement?>([.. source.Elements]);
        _tracesAsRead = _traces;
    }

    /// <summary>
    /// Creates the ink shape of <see cref="ShapeCollection.AddInk"/>: fits the points into the frame and makes their coordinates local to it.
    /// </summary>
    /// <param name="traces">The traces; at least one.</param>
    /// <param name="bounds">The frame, or <see langword="null"/> for the box that the ink covers.</param>
    /// <returns>The new, detached shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="traces"/> or an element of it is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="traces"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> has no area, or the frame is outside the coordinate range of a slide.</exception>
    internal static InkShape CreateNew(IReadOnlyList<InkTrace> traces, Rect2D? bounds)
    {
        ArgumentNullException.ThrowIfNull(traces);
        if (traces.Count == 0)
        {
            throw new ArgumentException("Ink has at least one trace; a content part without traces is an ink-actions shape.", nameof(traces));
        }

        foreach (InkTrace trace in traces)
        {
            ArgumentNullException.ThrowIfNull(trace, nameof(traces));
        }

        if (bounds is { IsEmpty: true })
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), bounds, "The bounds of ink have a positive width and height.");
        }

        InkBounds box = InkBounds.Compute(traces)!.Value;
        (double scaleX, double frameX, double frameWidth) = Place(box.Left.Emu, box.Width.Emu, bounds?.X.Emu, bounds?.Width.Emu);
        (double scaleY, double frameY, double frameHeight) = Place(box.Top.Emu, box.Height.Emu, bounds?.Y.Emu, bounds?.Height.Emu);

        // The leftmost and the highest point lie on the edges of the frame, so they are 0 in its coordinates.
        var local = new InkTrace[traces.Count];
        for (int i = 0; i < local.Length; i++)
        {
            var points = new InkPoint[traces[i].Points.Count];
            for (int p = 0; p < points.Length; p++)
            {
                InkPoint point = traces[i].Points[p];
                points[p] = point with
                {
                    X = ToLength((point.X.Emu - box.Left.Emu) * scaleX),
                    Y = ToLength((point.Y.Emu - box.Top.Emu) * scaleY),
                };
            }

            local[i] = traces[i] with { Points = points };
        }

        var transform = new DeclaredTransform(
            TransformValidation.CheckOffset(new Point2D(ToLength(frameX), ToLength(frameY)), nameof(bounds)),
            TransformValidation.CheckExtent(new Size2D(ToLength(frameWidth), ToLength(frameHeight)), nameof(bounds)),
            null,
            null,
            null);
        var target = new PartReference(NewRelationshipId, InkMLWriter.RelationshipType, NewPartName, InkContentPartMapping.InkMlContentType);
        return new InkShape(target, local, []) { IsNewPart = true, DeclaredTransform = transform };
    }

    /// <summary>
    /// Gets the frame after the traces change to <paramref name="traces"/>. The frame of ink holds the box of its points (<see cref="InkFrameMapping"/>), so when traces are added or
    /// removed, or a brush change moves the size up to which PowerPoint does not scale, the frame follows; the strokes that were not edited then stay where they were on the slide,
    /// whatever the rotation. Ink whose points lie where they did keeps the transform as declared, so an edit that is taken back gives the transform of before, without drift.
    /// </summary>
    /// <remarks>
    /// Flips do not count, since PowerPoint 16.0 draws ink as if it had none. One case can not be expressed by a frame: strokes that were stretched, but by so little that the new frame is
    /// within the smallest brush width of the points. PowerPoint then draws them unstretched, and the far edge of the ink is off by at most that width.
    /// </remarks>
    /// <param name="traces">The traces after the edit.</param>
    /// <returns>The frame to keep, or <see langword="null"/> when the shape declares no transform: there is then no frame to follow.</returns>
    private FollowedFrame? FollowTraces(ReadOnlyCollection<InkTrace> traces)
    {
        if (DeclaredTransform is not { } current)
        {
            return null;
        }

        // A transform set since the last edit is a new start: it is the frame of the traces as they are now, or, when none are left, of the last ones it can be measured by.
        FollowedFrame basis = _frame is { } kept && ReferenceEquals(kept.Result, current)
            ? kept
            : new FollowedFrame(_traces.Count == 0 && _frame is { } last ? last.Traces : _traces, current, current);
        return basis with { Result = MoveFrame(basis.Transform, basis.Traces, traces) };
    }

    private DeclaredTransform MoveFrame(DeclaredTransform transform, ReadOnlyCollection<InkTrace> from, ReadOnlyCollection<InkTrace> to)
    {
        if (transform is not { Offset: { } offset, Extent: { } extent }
            || InkBounds.Compute(from) is not { } before
            || InkBounds.Compute(to) is not { } after)
        {
            return transform;
        }

        InkFrameRule rule = GetFrameRule(to);
        var mapping = InkFrameMapping.Create(before, extent.Width, extent.Height, GetFrameRule(from));
        if (before == after && mapping == InkFrameMapping.Create(after, extent.Width, extent.Height, rule))
        {
            return transform;
        }

        double width = (after.Width.Emu + rule.StepX) * mapping.ScaleX;
        double height = (after.Height.Emu + rule.StepY) * mapping.ScaleY;
        (double left, double top) = mapping.ToFrame(after.Left, after.Top);

        // From the center of the old frame to the center of the new one, in the unrotated frame, then as it lies on the slide.
        double dx = left + ((width - mapping.Width) / 2.0);
        double dy = top + ((height - mapping.Height) / 2.0);
        (double sin, double cos) = (transform.Rotation ?? Angle.Zero).SinCos();
        double centerX = offset.X.Emu + (mapping.Width / 2.0) + (dx * cos) - (dy * sin);
        double centerY = offset.Y.Emu + (mapping.Height / 2.0) + (dx * sin) + (dy * cos);
        return transform with
        {
            Offset = new Point2D(ToCoordinate(centerX - (width / 2.0), Length.MinCoordinate.Emu), ToCoordinate(centerY - (height / 2.0), Length.MinCoordinate.Emu)),
            Extent = new Size2D(ToCoordinate(width, 0), ToCoordinate(height, 0)),
        };
    }
    /// <summary>Gets the mapping of the traces as they are now onto a frame.</summary>
    /// <param name="extent">The extent of the frame: that of <see cref="Shape.DeclaredTransform"/>.</param>
    /// <returns>The mapping, or <see langword="null"/> when there is no point.</returns>
    internal InkFrameMapping? GetFrameMapping(Size2D extent)
    {
        return InkBounds.Compute(_traces) is { } bounds ? InkFrameMapping.Create(bounds, extent.Width, extent.Height, GetFrameRule(_traces)) : null;
    }

    // The steps are those of the first trace of the part, as new traces are written in the contexts of the part where that is possible. How PowerPoint takes a part whose traces
    // have different ones was not measured.
    private InkFrameRule GetFrameRule(IReadOnlyList<InkTrace> traces)
    {
        if (_source is not { Elements.Count: > 0 } source)
        {
            return InkFrameRule.For(traces);
        }

        (double x, double y) = InkCoordinateMapper.Create(source.Elements[0].Context, source.Document).Steps;
        return InkFrameRule.For(traces, x, y);
    }

    // Places the points, which start at low and extend over ink, on an axis of the bounds. The frame is one step larger than the distance between the points, so that the scale of
    // PowerPoint is exactly 1 (InkFrameMapping). An axis on which the ink has no extent (a straight horizontal or vertical stroke, a dot) is not stretched: the stroke runs through the
    // middle of the bounds.
    private static (double Scale, double Offset, double Extent) Place(double low, double ink, double? offset, double? extent)
    {
        const double Step = InkFrameRule.PowerPointStep;
        if (offset is not { } x || extent is not { } size)
        {
            return (1.0, low, ink + Step);
        }

        if (ink <= 0.0)
        {
            return (1.0, x + (size / 2.0), Step);
        }

        return ((size > Step ? size - Step : size) / ink, x, size);
    }

    private static Length ToLength(double emu)
    {
        return Length.From(emu, LengthUnit.Emu);
    }

    private static Length ToCoordinate(double emu, long minimum)
    {
        return ToLength(Math.Clamp(emu, minimum, Length.MaxCoordinate.Emu));
    }

    // Which element each trace of a changed list comes from: the list keeps the order, with one trace appended or the one at an index removed.
    private ReadOnlyCollection<InkTraceElement?>? OriginsWithAppended()
    {
        return _origins is null ? null : new ReadOnlyCollection<InkTraceElement?>([.. _origins, null]);
    }

    private ReadOnlyCollection<InkTraceElement?>? OriginsWithout(int index)
    {
        if (_origins is null)
        {
            return null;
        }

        var origins = new List<InkTraceElement?>(_origins);
        origins.RemoveAt(index);
        return new ReadOnlyCollection<InkTraceElement?>(origins);
    }

    // The transform that the edits started from with the traces it framed, and the transform that the last edit gave. Each edit is measured from the start, so that rounding does not add up.
    private sealed record FollowedFrame(ReadOnlyCollection<InkTrace> Traces, DeclaredTransform Transform, DeclaredTransform Result);
}
