// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Formats.InkML;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>
/// Ink: a content part whose target is an InkML part that holds traces (spec 15 section 3.6, FR-MED-180, IR-MED-002). The
/// traces and the brushes they are drawn with are modeled; the part itself is preserved, so what the model does not describe
/// (annotations, Office ink metadata, unedited traces) is written back unchanged (FR-MED-186, FR-MED-187).
/// </summary>
/// <remarks>
/// <para>
/// Coordinates of the points are in the local space of the content part (section 6.11); moving or resizing the frame changes
/// the transform of the content part and never the points. Adding or removing a trace moves the frame with the ink, in the
/// same change, so that the other strokes stay where they are on the slide. A content part whose InkML has no traces is an
/// <see cref="InkActionsShape"/>, not an ink shape.
/// </para>
/// <para>
/// <see cref="Traces"/> and <see cref="Brushes"/> are read-only snapshots: a change replaces the list, so a list that was read
/// earlier keeps the content it had. Each mutating method records one change of the shape.
/// </para>
/// </remarks>
public sealed partial class InkShape : ContentPart
{
    private static readonly ReadOnlyCollection<InkTrace> s_noTraces = new([]);
    private static readonly ReadOnlyCollection<InkBrush> s_noBrushes = new([]);

    private ReadOnlyCollection<InkTrace> _traces = s_noTraces;
    private ReadOnlyCollection<InkBrush> _brushes = s_noBrushes;

    /// <summary>Initializes a detached ink shape without traces or brushes.</summary>
    /// <param name="target">The InkML part referenced by the element's <c>r:id</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    internal InkShape(PartReference target)
        : base(target)
    {
    }

    /// <summary>
    /// Initializes a detached ink shape with the traces and brushes a reader found. A brush that a trace uses and that is not in
    /// <paramref name="brushes"/> is added to the brush list; equal brushes are listed once.
    /// </summary>
    /// <param name="target">The InkML part referenced by the element's <c>r:id</c>.</param>
    /// <param name="traces">The traces in document order.</param>
    /// <param name="brushes">The brushes the InkML context defines, in order.</param>
    /// <exception cref="ArgumentNullException">An argument or an element of one is <see langword="null"/>.</exception>
    internal InkShape(PartReference target, IReadOnlyList<InkTrace> traces, IReadOnlyList<InkBrush> brushes)
        : base(target)
    {
        ArgumentNullException.ThrowIfNull(traces);
        ArgumentNullException.ThrowIfNull(brushes);
        var brushList = new List<InkBrush>(brushes.Count);
        foreach (InkBrush brush in brushes)
        {
            ArgumentNullException.ThrowIfNull(brush);
            AddBrush(brushList, brush);
        }

        var traceList = new List<InkTrace>(traces.Count);
        foreach (InkTrace trace in traces)
        {
            ArgumentNullException.ThrowIfNull(trace);
            traceList.Add(trace);
            AddBrush(brushList, trace.Brush);
        }

        _traces = new ReadOnlyCollection<InkTrace>(traceList);
        _brushes = new ReadOnlyCollection<InkBrush>(brushList);
    }

    /// <summary>Gets <see cref="ShapeKind.Ink"/>.</summary>
    /// <remarks>Maps to <c>p:contentPart</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public override ShapeKind Kind => ShapeKind.Ink;

    /// <summary>Gets the traces in document order, which is drawing order (RR-MED-010). Never <see langword="null"/>.</summary>
    /// <remarks>Maps to <c>inkml:trace</c> (W3C InkML).</remarks>
    public IReadOnlyList<InkTrace> Traces => _traces;

    /// <summary>
    /// Gets the brushes of the ink in order of definition: the brushes of the InkML context, then each brush that a trace added
    /// with <see cref="AddTrace"/> or <see cref="SetBrush"/> brought. A brush stays listed when no trace uses it any more.
    /// Equal brushes are listed once. Never <see langword="null"/>.
    /// </summary>
    public IReadOnlyList<InkBrush> Brushes => _brushes;

    /// <summary>
    /// Appends a trace of <paramref name="points"/> drawn with <paramref name="brush"/>. The points are copied. The new trace has
    /// no ID and is not timed; the writer gives it an ID.
    /// </summary>
    /// <param name="points">The points in content-part local coordinates; at least one.</param>
    /// <param name="brush">The brush; it is added to <see cref="Brushes"/> when no equal brush is there.</param>
    /// <returns>The new trace, which is the last of <see cref="Traces"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> or <paramref name="brush"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="points"/> is empty, or the pressure of a point is negative, infinite or not a number. Nothing changes.</exception>
    /// <remarks>Maps to <c>inkml:trace</c> (W3C InkML).</remarks>
    public InkTrace AddTrace(IReadOnlyList<InkPoint> points, InkBrush brush)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(brush);
        var trace = new InkTrace(null, brush, points, null, null);

        var traces = new List<InkTrace>(_traces.Count + 1);
        traces.AddRange(_traces);
        traces.Add(trace);
        Replace(traces, WithBrush(brush), OriginsWithAppended());
        return trace;
    }

    /// <summary>Removes <paramref name="trace"/>. Its brush stays in <see cref="Brushes"/>.</summary>
    /// <param name="trace">A trace of <see cref="Traces"/>, found by reference.</param>
    /// <exception cref="ArgumentNullException"><paramref name="trace"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="trace"/> is not a trace of this shape (for example, it was replaced by <see cref="SetBrush"/>). Nothing changes.</exception>
    /// <remarks>Maps to <c>inkml:trace</c> (W3C InkML).</remarks>
    public void RemoveTrace(InkTrace trace)
    {
        int index = IndexOfTrace(trace);
        var traces = new List<InkTrace>(_traces);
        traces.RemoveAt(index);
        Replace(traces, _brushes, OriginsWithout(index));
    }

    /// <summary>
    /// Draws <paramref name="trace"/> with <paramref name="brush"/>: the trace is replaced, at the same position, by a copy that
    /// has the new brush, so <paramref name="trace"/> itself is no longer a trace of this shape. A brush equal to the trace's own
    /// changes nothing.
    /// </summary>
    /// <param name="trace">A trace of <see cref="Traces"/>, found by reference.</param>
    /// <param name="brush">The new brush; it is added to <see cref="Brushes"/> when no equal brush is there.</param>
    /// <exception cref="ArgumentNullException"><paramref name="trace"/> or <paramref name="brush"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="trace"/> is not a trace of this shape. Nothing changes.</exception>
    /// <remarks>Maps to <c>inkml:trace@brushRef</c> (W3C InkML).</remarks>
    public void SetBrush(InkTrace trace, InkBrush brush)
    {
        ArgumentNullException.ThrowIfNull(brush);
        int index = IndexOfTrace(trace);
        if (trace.Brush.Equals(brush))
        {
            return;
        }

        var traces = new List<InkTrace>(_traces)
        {
            [index] = trace with { Brush = brush },
        };
        Replace(traces, WithBrush(brush), _origins);
    }

    /// <summary>
    /// Creates the shape of a content part whose InkML target a reader has read: an <see cref="InkShape"/> when the InkML holds
    /// traces, an <see cref="InkActionsShape"/> that keeps <paramref name="content"/> when it holds none (FR-MED-180).
    /// </summary>
    /// <param name="target">The InkML part referenced by the element's <c>r:id</c>.</param>
    /// <param name="traces">The traces read, in document order; empty when the InkML has none.</param>
    /// <param name="brushes">The brushes of the InkML context.</param>
    /// <param name="content">What the ink-actions shape preserves; used only when there are no traces.</param>
    /// <returns>The new, detached shape.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static ContentPart Create(PartReference target, IReadOnlyList<InkTrace> traces, IReadOnlyList<InkBrush> brushes, PreservedPayload content)
    {
        ArgumentNullException.ThrowIfNull(traces);
        ArgumentNullException.ThrowIfNull(content);
        return traces.Count == 0
            ? new InkActionsShape(target, content)
            : new InkShape(target, traces, brushes);
    }

    private static void AddBrush(List<InkBrush> brushes, InkBrush brush)
    {
        if (!brushes.Contains(brush))
        {
            brushes.Add(brush);
        }
    }

    private ReadOnlyCollection<InkBrush> WithBrush(InkBrush brush)
    {
        if (_brushes.Contains(brush))
        {
            return _brushes;
        }

        var brushes = new List<InkBrush>(_brushes.Count + 1);
        brushes.AddRange(_brushes);
        brushes.Add(brush);
        return new ReadOnlyCollection<InkBrush>(brushes);
    }

    private int IndexOfTrace(InkTrace trace)
    {
        ArgumentNullException.ThrowIfNull(trace);
        for (int i = 0; i < _traces.Count; i++)
        {
            if (ReferenceEquals(_traces[i], trace))
            {
                return i;
            }
        }

        throw new ArgumentException("The trace is not a trace of this ink shape.", nameof(trace));
    }

    // One mutation: the lists and the frame that follows them are journaled before any is written, then one change is recorded.
    private void Replace(List<InkTrace> traces, ReadOnlyCollection<InkBrush> brushes, ReadOnlyCollection<InkTraceElement?>? origins)
    {
        var newTraces = new ReadOnlyCollection<InkTrace>(traces);
        FollowedFrame? frame = FollowTraces(newTraces);
        ModelProperty.WillSet(this, ref _traces);
        ModelProperty.WillSet(this, ref _brushes);
        ModelProperty.WillSet(this, ref _origins);
        ModelProperty.WillSet(this, ref _frame);
        _traces = newTraces;
        _brushes = brushes;
        _origins = origins;
        _frame = frame;
        if (frame is not null)
        {
            ReplaceTransform(frame.Result);
        }

        OnChanged(ChangeKind.Property);
    }
}
