// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Paints;

namespace PowerSharp.Rendering.Raster.Strokes;

/// <summary>
/// Draws a <c>StrokePath</c> command: turns the stroke into an outline with the shared S03.03 stroker in user space
/// and fills the outline, mapped to device space, with the non-zero rule through the fill pipeline of S25.01 (spec 25 section 4.6,
/// FR-RAS-110, RR-RAS-005, T25.02.01).
/// </summary>
/// <remarks>
/// <para>
/// <b>Outline.</b> <see cref="Stroker.Stroke(Path, StrokeStyle, Matrix3x2, float, IBufferWriter{Vector2}, IBufferWriter{FlatSubpath})"/> offsets
/// the flattened centreline by half the width on both sides in the user space of the path, with the joins, caps and the miter-to-bevel
/// fallback of the style (FR-RAS-114), and splits a dashed style into dashes along the centreline from the dash offset first, capping
/// the dashes when <see cref="StrokeStyle.CapsOnDashes"/> is set (FR-RAS-113); this is <see cref="Dasher"/> and the dash stroking of the
/// stroker in one call, which keeps the corners of the path as joins. The tolerance is <see cref="StrokeTolerance"/>, 0.1 ÷ s_max, so
/// that the outline is as accurate in device pixels under any scale. The outline points are then mapped by the current transform
/// exactly like the points of a filled path (<see cref="PowerSharp.Rendering.Raster.Geometry.DeviceFlattener"/>), so that a
/// non-uniform transform gives the elliptical pen of PDF and SVG.
/// </para>
/// <para>
/// <b>Fill.</b> The outline is made of closed polygons that all wind the same way, so the non-zero rule fills their union however the
/// path overlaps itself. The paint, the clip, the antialias flag and the compositing are those of a fill (<see cref="FillRenderer"/>).
/// A transform with s_max = 0 or without a finite inverse draws nothing, silently, like a path without area. Hairlines (width 0) and
/// strokes thinner than one device pixel are drawn by the tasks T25.02.02 and T25.02.03; until then a hairline draws nothing. The paint
/// source comes from the <see cref="ShaderFactory"/> with the current transform, so a paint kind without a shader yet draws nothing.
/// </para>
/// <para>
/// <b>Allocation.</b> The outline buffers are rented from the memory budget and kept from stroke to stroke, so a page allocates no
/// managed memory per stroke once they have grown to the largest outline (NFR-RAS-003). A renderer belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class StrokeRasterizer : IDisposable
{
    // The size of the first outline buffers: 1,024 points, 8 KiB; 64 contours.
    private const int InitialPoints = 1024;
    private const int InitialContours = 64;

    private readonly OutlineBuffer<Vector2> _points;
    private readonly OutlineBuffer<FlatSubpath> _contours;

    /// <summary>Initializes a rasterizer whose outline buffers are rented from a budget.</summary>
    /// <param name="budget">The resource budget of the render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal StrokeRasterizer(ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _points = new OutlineBuffer<Vector2>(budget, InitialPoints);
        _contours = new OutlineBuffer<FlatSubpath>(budget, InitialContours);
    }

    /// <summary>
    /// Strokes the path of a command into <see cref="RasterState.Target"/> of the context. Does nothing for a paint that the <see cref="ShaderFactory"/>
    /// has no source for, for a hairline, for a transform that cannot place a stroke and for a command that the guards refuse.
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="command">The command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal void Stroke(RenderContext context, StrokePathView command)
    {
        ArgumentNullException.ThrowIfNull(context);
        DisplayList? page = context.Page;
        if (page is null
            || !page.Resources.Paints.TryGet(command.Paint, out Paint? paint)
            || !page.Resources.Paths.TryGet(command.Path, out Path? path)
            || !page.Resources.Strokes.TryGet(command.Stroke, out StrokeStyle? style)
            || style.IsHairline)
        {
            return;
        }

        Matrix3x2 transform = context.State.Transform;
        if (!StrokeTolerance.TryFor(transform, out float tolerance))
        {
            return;
        }

        if (!ShaderFactory.TryCreate(paint, transform, out SpanSource source))
        {
            return;
        }

        source = context.Layers.ApplyDirectOpacity(in source);
        if (source.IsTransparent
            || !HandlerGuards.TryGetStrokeBox(context, command, out HandlerGuards.PixelBox box))
        {
            return;
        }

        _points.Clear();
        _contours.Clear();
        try
        {
            Stroker.Stroke(path, style, Matrix3x2.Identity, tolerance, _points, _contours);
        }
        catch (ArgumentException)
        {
            // The hairline and the transform were checked above, so the one reason left is an outline beyond the range of a float.
            HandlerGuards.ReportNonFinite(context, Opcode.StrokePath, "outline");
            return;
        }

        if (_contours.Count == 0)
        {
            return;
        }

        context.Fills.FillOutline(context, Opcode.StrokePath, _points.WrittenSpan, _contours.WrittenSpan, in transform, box, FillRule.NonZero, in source);
    }

    /// <summary>Returns the buffers to the budget.</summary>
    public void Dispose()
    {
        _contours.Dispose();
        _points.Dispose();
    }

    // A buffer that the stroker writes its outline to, rented from the memory budget so that an outline that does not fit fails with
    // PS0511 before the memory is taken, and kept from stroke to stroke.
    private sealed class OutlineBuffer<T> : IBufferWriter<T>, IDisposable
    {
        private readonly ResourceBudget _budget;
        private readonly int _initialCapacity;
        private RentedBuffer<T>? _buffer;
        private int _count;

        internal OutlineBuffer(ResourceBudget budget, int initialCapacity)
        {
            _budget = budget;
            _initialCapacity = initialCapacity;
        }

        internal int Count => _count;

        internal ReadOnlySpan<T> WrittenSpan => _buffer is null ? default : _buffer.Array.AsSpan(0, _count);

        internal void Clear()
        {
            _count = 0;
        }

        public void Advance(int count)
        {
            if (count < 0 || _buffer is null || count > _buffer.Length - _count)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "The count is negative or beyond the space that was handed out.");
            }

            _count += count;
        }

        public Memory<T> GetMemory(int sizeHint = 0)
        {
            RentedBuffer<T> buffer = Ensure(sizeHint);
            return buffer.Array.AsMemory(_count, buffer.Length - _count);
        }

        public Span<T> GetSpan(int sizeHint = 0)
        {
            RentedBuffer<T> buffer = Ensure(sizeHint);
            return buffer.Array.AsSpan(_count, buffer.Length - _count);
        }

        public void Dispose()
        {
            _buffer?.Dispose();
            _buffer = null;
            _count = 0;
        }

        private RentedBuffer<T> Ensure(int sizeHint)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
            int needed = Math.Max(sizeHint, 1);
            int capacity = _buffer?.Length ?? 0;
            if (_buffer is not null && capacity - _count >= needed)
            {
                return _buffer;
            }

            long wanted = Math.Max(Math.Max(2L * capacity, (long)_count + needed), _initialCapacity);
            if (wanted > Array.MaxLength)
            {
                // No array can hold the outline, so the budget cannot either, whatever it is configured to.
                long configured = Math.Min(_budget.Limits.MemoryBudgetBytes, Array.MaxLength);
                _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, configured, wanted);
            }

            RentedBuffer<T> bigger = _budget.Buffers.Rent<T>((int)wanted);
            if (_buffer is not null)
            {
                Array.Copy(_buffer.Array, bigger.Array, _count);
                _buffer.Dispose();
            }

            _buffer = bigger;
            return bigger;
        }
    }
}
